namespace OrdoHuberti.Control.Contracts;

// Datové objekty API Controlu. Soubor nemá žádné závislosti, protože ho přímo sdílí i WPF klient (odkazem na zdrojový soubor).

public sealed record InstanceSummaryDto(
    Guid Id, string Customer, string Slug, string Status, string StatusText, string LicenseText, string LicenseCss,
    string OrderNumber, DateOnly? ValidTo, int? DaysLeft, decimal? PriceCzk, DateOnly? PaidOn,
    IReadOnlyList<string> Honitby, bool Provisioned, bool IsRegisteredExisting);

public sealed record HonitbaDto(Guid Id, string Name, string? UhulCode, decimal AreaHa, bool InInstance);

public sealed record InstanceDetailDto(
    InstanceSummaryDto Summary, DateOnly ValidFrom, string? InvoiceNumber, string? Note, string? DatabasePath,
    IReadOnlyList<HonitbaDto> Honitby, string? Hospodar, string? HospodarEmail, string? Admin, string? AdminEmail,
    string? ContactName, string? ContactEmail);

public sealed record LicenseUpdateDto(DateOnly ValidFrom, DateOnly? ValidTo, decimal? PriceCzk, string? InvoiceNumber, DateOnly? PaidOn, string? Note);

/// <summary>Draft, Trial, Active nebo Suspended.</summary>
public sealed record StatusChangeDto(string Status);

public sealed record CatalogItemDto(Guid Id, string UhulCode, string Name, double AreaHa, string? Region, string? District, string? Municipality, Guid? ActivatedInInstance);

/// <summary>State: Inactive, Pending (probíhá aktivace) nebo Active.</summary>
public sealed record CatalogRowDto(
    Guid Id, string UhulCode, string Name, double AreaHa, string? Region, string? District, string? Municipality,
    string State, string StateText, Guid? InstanceId, string? Customer);

public sealed record CatalogListDto(int Total, int Active, int Pending, int Inactive, IReadOnlyList<CatalogRowDto> Items);

public sealed record NewOrderHonitbaDto(Guid CatalogId, string Name, bool ConfirmDuplicate);

public sealed record NewOrderDto(
    string CustomerName, string? Ico, string? Address,
    string? ContactTitleBefore, string? ContactName, string? ContactTitleAfter, string? ContactEmail, string? ContactPhone,
    string? HospodarTitleBefore, string? HospodarName, string? HospodarTitleAfter, string? HospodarEmail, string? HospodarPhone,
    string? AdminTitleBefore, string? AdminName, string? AdminTitleAfter, string? AdminEmail,
    string? OrderNumber, DateOnly? ValidFrom, DateOnly? ValidTo, decimal? PriceCzk,
    IReadOnlyList<NewOrderHonitbaDto> Honitby);

public sealed record NewCustomerDto(string Name, string? Ico, string? HospodarName, string? HospodarEmail, DateOnly? ValidFrom, DateOnly? ValidTo);

/// <summary>Kopie honitby. Bez TargetInstanceId se vytvoří nový zákazník, objednávka a instance (NewCustomer je pak povinný).</summary>
public sealed record CopyHonitbaDto(
    Guid SourceInstanceId, Guid SourceHonitbaId, Guid? TargetInstanceId, string NewName,
    bool IncludeData, bool ConfirmData, bool AllowOverwrite, NewCustomerDto? NewCustomer);

public sealed record AuditDto(DateTime At, string Actor, string Action, string? Detail);

public sealed record BackupDto(string Name, DateTime At, long SizeBytes);

public sealed record BackupStateDto(string Directory, bool IncludesInstances, IReadOnlyList<BackupDto> Items);

public sealed record ApiResultDto(string Message, Guid? InstanceId = null);

/// <summary>Demo z veřejného dema (běží v Azure samostatně); Control ho jen zprostředkuje.</summary>
public sealed record DemoDto(Guid Id, string Email, string TenantName, string? UhulCode, DateTime CreatedAt, DateTime ExpiresAt, bool Locked, int DaysLeft);

public sealed record ApiErrorDto(string Error);
