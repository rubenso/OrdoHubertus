using System.Net;
using System.Net.Mail;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Nastavení SMTP; hodnoty se berou ze sekce "Email" (v Azure např. Email__Host, Email__Password).</summary>
public sealed class EmailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string? From { get; set; }
    public string FromName { get; set; } = "OrdoHuberti";
    public bool EnableSsl { get; set; } = true;
}

public sealed class WelcomeMailer : IWelcomeMailer
{
    private readonly EmailOptions _o;
    private readonly ILogger<WelcomeMailer> _log;

    public WelcomeMailer(IConfiguration config, ILogger<WelcomeMailer> log)
    {
        _o = config.GetSection("Email").Get<EmailOptions>() ?? new EmailOptions();
        _log = log;
    }

    // Odesílatel se bere z Email:From, jinak z přihlašovacího jména SMTP (u Gmailu je to stejná adresa).
    private string? Sender => !string.IsNullOrWhiteSpace(_o.From) ? _o.From.Trim() : _o.User?.Trim();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_o.Host) && !string.IsNullOrWhiteSpace(Sender);

    public Task<string?> SendAsync(string toEmail, string fullName, string loginEmail, string password, string appUrl) =>
        SendMessageAsync(toEmail, "Přístup do aplikace OrdoHuberti",
            $"Dobrý den, {fullName},{Environment.NewLine}{Environment.NewLine}" +
            $"byl vám vytvořen přístup do aplikace OrdoHuberti.{Environment.NewLine}{Environment.NewLine}" +
            $"Adresa: {appUrl}{Environment.NewLine}" +
            $"Přihlašovací e-mail: {loginEmail}{Environment.NewLine}" +
            $"Heslo: {password}{Environment.NewLine}{Environment.NewLine}" +
            $"Heslo si po přihlášení prosím změňte.{Environment.NewLine}");

    public async Task<string?> SendMessageAsync(string toEmail, string subject, string body)
    {
        if (!IsConfigured) return "Odesílání e-mailů není na serveru nastavené.";
        try
        {
            using var msg = new MailMessage
            {
                From = new MailAddress(Sender!, _o.FromName),
                Subject = subject,
                Body = body,
            };
            msg.To.Add(new MailAddress(toEmail));
            using var smtp = new SmtpClient(_o.Host!, _o.Port) { EnableSsl = _o.EnableSsl };
            if (!string.IsNullOrWhiteSpace(_o.User)) smtp.Credentials = new NetworkCredential(_o.User, _o.Password?.Replace(" ", ""));
            await smtp.SendMailAsync(msg);
            return null;
        }
        catch (Exception e) when (e is SmtpException or FormatException or InvalidOperationException)
        {
            _log.LogWarning(e, "Odeslání e-mailu selhalo.");
            return "E-mail se nepodařilo odeslat: " + e.Message;
        }
    }
}
