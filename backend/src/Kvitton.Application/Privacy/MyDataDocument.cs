namespace Kvitton.Application.Privacy;

public sealed record MyDataDocument(
    string Format,
    int Version,
    DateTimeOffset ExportedAtUtc,
    string Notice,
    MyDataAccount Account,
    MyDataProfile? Profile,
    IReadOnlyList<MyDataReceipt> Receipts,
    IReadOnlyList<MyDataCategory> Categories,
    IReadOnlyList<MyDataBudget> Budgets,
    IReadOnlyList<MyDataWarranty> Warranties)
{
    public const string FormatMarker = "kvitton-data-export";

    public const int CurrentVersion = 1;

    public const string NoticeText =
        "Detta är en kopia av de personuppgifter Kvitton lagrar om ditt konto. "
        + "Arkivet innehåller ditt konto, din profil, dina kvitton med rader, dina budgetar, "
        + "dina garantier och dina egna kategorier, samt originalbilderna för varje kvitto under "
        + "mappen bilder/. Belopp och datum återges som de är lagrade. "
        + "Vissa lagrade fält ingår ännu inte (platskoordinater på kvitton, momsuppdelning per sats, "
        + "dubblettflaggor, bearbetningshistorik och kategoriregler) — se "
        + "docs/gaps/the-gdpr-export-omits-some-stored-personal-data.md.";
}

public sealed record MyDataAccount(
    Guid UserId,
    string Email,
    bool EmailVerified,
    IReadOnlyList<string> Roles);

public sealed record MyDataProfile(
    string? DisplayName,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity,
    string? HomeCountryCode,
    decimal? HomeLatitude,
    decimal? HomeLongitude,
    DateTimeOffset? HomeGeocodedAtUtc);

public sealed record MyDataReceipt(
    Guid Id,
    string Status,
    DateOnly? TransactionDate,
    string? MerchantName,
    string? CategoryName,
    string? CurrencyCode,
    decimal? Subtotal,
    decimal? Tax,
    decimal? Tip,
    decimal? Total,
    bool IsBusinessExpense,
    string? ImageFile,
    IReadOnlyList<MyDataReceiptItem> Items);

public sealed record MyDataReceiptItem(
    int SortOrder,
    string Description,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    decimal? VatRate,
    string? ProductCode);

public sealed record MyDataCategory(
    Guid Id,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    bool IsActive);

public sealed record MyDataBudget(
    Guid Id,
    Guid? CategoryId,
    string PeriodType,
    decimal AmountLimit,
    string CurrencyCode,
    DateOnly StartDate,
    bool IsActive);

public sealed record MyDataWarranty(
    Guid Id,
    Guid ReceiptId,
    Guid? ReceiptItemId,
    string ProductName,
    int WarrantyMonths,
    DateOnly PurchaseDate,
    DateOnly ExpiresOn,
    string? Note,
    DateTimeOffset? ReminderSentAtUtc);
