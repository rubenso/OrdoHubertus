using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Web.Services.Isds;

/// <summary>Chyba komunikace s ISDS; zpráva je určena uživateli a neobsahuje přihlašovací údaje.</summary>
public sealed class IsdsException(string message) : Exception(message);

public sealed record IsdsBoxInfo(string BoxId, string Name, int Privileges)
{
    public bool CanSend => (Privileges & 0x4) != 0;
    public bool CanList => (Privileges & 0x8) != 0;
}

/// <summary>
/// Klient SOAP webových služeb Informačního systému datových schránek (ISDS), jmenný prostor v20.
/// Adresa serveru se volí jen podle prostředí, nikdy z uživatelského vstupu.
/// </summary>
public sealed class IsdsClient
{
    private static readonly XNamespace Ns = "http://isds.czechpoint.cz/v20";
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public const int MaxFiles = 100;
    public const long MaxTotalBytes = 20L * 1024 * 1024;

    private readonly HttpClient _http;

    public IsdsClient(HttpClient http) => _http = http;

    public static string BaseUrl(IsdsEnvironment env) =>
        env == IsdsEnvironment.Test ? "https://ws1.datovka-test.gov.cz" : "https://ws1.datovka.gov.cz";

    public async Task<IsdsBoxInfo> GetBoxInfoAsync(IsdsEnvironment env, string login, string password, CancellationToken ct = default)
    {
        var owner = await CallAsync(env, login, password, "/DS/DsManage", "GetOwnerInfoFromLogin2", [new XElement(Ns + "dbDummy")], ct);
        var info = owner.Descendants().FirstOrDefault(e => e.Name.LocalName == "dbOwnerInfo") ?? owner;
        var id = Text(info, "dbID");
        if (id.Length == 0) throw new IsdsException("Odpověď ISDS neobsahuje identifikátor datové schránky.");

        var name = Text(info, "firmName");
        if (name.Length == 0) name = $"{Text(info, "pnFirstName")} {Text(info, "pnLastName")}".Trim();

        var user = await CallAsync(env, login, password, "/DS/DsManage", "GetUserInfoFromLogin2", [new XElement(Ns + "dbDummy")], ct);
        int.TryParse(Text(user, "userPrivils"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var privileges);
        return new IsdsBoxInfo(id, name, privileges);
    }

    public async Task<List<IsdsMessageInfo>> ListMessagesAsync(IsdsEnvironment env, string login, string password, bool received,
        DateTime from, DateTime to, int limit = 100, CancellationToken ct = default)
    {
        var op = received ? "GetListOfReceivedMessages" : "GetListOfSentMessages";
        var orgUnit = received ? "dmRecipientOrgUnitNum" : "dmSenderOrgUnitNum";
        object[] content =
        [
            new XElement(Ns + "dmFromTime", from.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
            new XElement(Ns + "dmToTime", to.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
            Nil(orgUnit),
            new XElement(Ns + "dmStatusFilter", "1022"),
            new XElement(Ns + "dmOffset", "1"),
            new XElement(Ns + "dmLimit", Math.Clamp(limit, 1, 500).ToString(CultureInfo.InvariantCulture))
        ];
        var response = await CallAsync(env, login, password, "/DS/dx", op, content, ct);
        return ParseRecords(response);
    }

    /// <summary>Odešle datovou zprávu a vrátí její identifikátor.</summary>
    public async Task<string> SendMessageAsync(IsdsEnvironment env, string login, string password, string recipientBoxId, string subject,
        string? toHands, string? senderRef, IReadOnlyList<IsdsAttachment> files, CancellationToken ct = default)
    {
        var content = new List<object>
        {
            BuildEnvelope(recipientBoxId, subject, toHands, senderRef),
            BuildFiles(files)
        };
        var response = await CallAsync(env, login, password, "/DS/dz", "CreateMessage", content, ct);
        var id = Text(response, "dmID");
        if (id.Length == 0) throw new IsdsException("Zpráva byla přijata, ale ISDS nevrátil její identifikátor. Zkontrolujte seznam odeslaných zpráv.");
        return id;
    }

    internal static XElement BuildEnvelope(string recipientBoxId, string subject, string? toHands, string? senderRef)
    {
        // Pořadí prvků je dáno schématem ISDS; nepoužité povinné prvky jsou xsi:nil.
        return new XElement(Ns + "dmEnvelope",
            Nil("dmSenderOrgUnit"),
            Nil("dmSenderOrgUnitNum"),
            new XElement(Ns + "dbIDRecipient", recipientBoxId),
            Nil("dmRecipientOrgUnit"),
            Nil("dmRecipientOrgUnitNum"),
            string.IsNullOrWhiteSpace(toHands) ? Nil("dmToHands") : new XElement(Ns + "dmToHands", toHands.Trim()),
            new XElement(Ns + "dmAnnotation", subject),
            Nil("dmRecipientRefNumber"),
            string.IsNullOrWhiteSpace(senderRef) ? Nil("dmSenderRefNumber") : new XElement(Ns + "dmSenderRefNumber", senderRef.Trim()),
            Nil("dmRecipientIdent"),
            Nil("dmSenderIdent"),
            Nil("dmLegalTitleLaw"),
            Nil("dmLegalTitleYear"),
            Nil("dmLegalTitleSect"),
            Nil("dmLegalTitlePar"),
            Nil("dmLegalTitlePoint"),
            Nil("dmPersonalDelivery"),
            Nil("dmAllowSubstDelivery"));
    }

    internal static XElement BuildFiles(IReadOnlyList<IsdsAttachment> files)
    {
        var el = new XElement(Ns + "dmFiles");
        for (var i = 0; i < files.Count; i++)
        {
            var f = files[i];
            el.Add(new XElement(Ns + "dmFile",
                new XAttribute("dmMimeType", f.MimeType),
                new XAttribute("dmFileMetaType", i == 0 ? "main" : "enclosure"),
                new XAttribute("dmFileDescr", f.FileName),
                new XElement(Ns + "dmEncodedContent", Convert.ToBase64String(f.Content))));
        }
        return el;
    }

    internal static string BuildRequest(string operation, IEnumerable<object> content) =>
        new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(Soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soapenv", Soap),
                new XAttribute(XNamespace.Xmlns + "p", Ns),
                new XAttribute(XNamespace.Xmlns + "xsi", Xsi),
                new XElement(Soap + "Body", new XElement(Ns + operation, content)))).ToString(SaveOptions.DisableFormatting);

    internal static List<IsdsMessageInfo> ParseRecords(XElement response)
    {
        var list = new List<IsdsMessageInfo>();
        foreach (var rec in response.Descendants().Where(e => e.Name.LocalName == "dmRecord"))
        {
            var id = Text(rec, "dmID");
            if (id.Length == 0) id = rec.Attributes().FirstOrDefault(a => a.Name.LocalName == "dmID")?.Value ?? "";
            int.TryParse(Text(rec, "dmMessageStatus"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var status);
            list.Add(new IsdsMessageInfo(id, Text(rec, "dbIDSender"), Text(rec, "dmSender"), Text(rec, "dbIDRecipient"), Text(rec, "dmRecipient"),
                Text(rec, "dmAnnotation"), status, Time(Text(rec, "dmDeliveryTime")), Time(Text(rec, "dmAcceptanceTime"))));
        }
        return list;
    }

    private static DateTime? Time(string s) =>
        DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? d.LocalDateTime : null;

    private static XElement Nil(string name) => new(Ns + name, new XAttribute(Xsi + "nil", "true"));

    private static string Text(XElement scope, string localName) =>
        scope.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim() ?? "";

    private async Task<XElement> CallAsync(IsdsEnvironment env, string login, string password, string service, string operation,
        IEnumerable<object> content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl(env) + service)
        {
            Content = new StringContent(BuildRequest(operation, content), new UTF8Encoding(false), "text/xml")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{password}")));
        request.Headers.TryAddWithoutValidation("SOAPAction", "\"\"");

        string body;
        HttpStatusCode code;
        try
        {
            using var response = await _http.SendAsync(request, ct);
            code = response.StatusCode;
            body = await response.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IsdsException("Datová schránka neodpověděla včas. Zkuste to znovu.");
        }
        catch (HttpRequestException)
        {
            throw new IsdsException("S datovou schránkou se nepodařilo spojit. Zkuste to znovu později.");
        }

        if (code == HttpStatusCode.Unauthorized)
            throw new IsdsException("Přihlášení do datové schránky se nezdařilo. Zkontrolujte jméno, heslo a prostředí; v nastavení schránky musí být povolen přístup přes webové služby a heslo nesmí být prošlé.");

        XElement? first = null;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(body), settings);
            var doc = XDocument.Load(reader);
            first = doc.Descendants(Soap + "Body").FirstOrDefault()?.Elements().FirstOrDefault();
        }
        catch (XmlException)
        {
        }

        if (first is null || first.Name == Soap + "Fault")
            throw new IsdsException($"Datová schránka vrátila neočekávanou odpověď (HTTP {(int)code}).");

        var statusCode = Text(first, "dmStatusCode");
        var statusMessage = Text(first, "dmStatusMessage");
        if (statusCode.Length == 0)
        {
            statusCode = Text(first, "dbStatusCode");
            statusMessage = Text(first, "dbStatusMessage");
        }
        if (statusCode.Length > 0 && statusCode != "0000")
            throw new IsdsException($"Datová schránka odmítla požadavek: {(statusMessage.Length > 0 ? statusMessage : "bez popisu")} (kód {statusCode}).");
        if (!((int)code is >= 200 and < 300) && statusCode.Length == 0)
            throw new IsdsException($"Datová schránka vrátila chybu (HTTP {(int)code}).");
        return first;
    }
}
