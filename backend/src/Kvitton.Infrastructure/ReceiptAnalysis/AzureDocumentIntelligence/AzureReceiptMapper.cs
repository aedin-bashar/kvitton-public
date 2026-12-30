using System.Collections.ObjectModel;
using System.Globalization;
using Azure.AI.DocumentIntelligence;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

internal sealed class AzureReceiptMapper : IAzureReceiptMapper
{
    internal const string DefaultCurrencyCode = "SEK";

    internal const decimal AssumedCurrencyConfidence = 0.89m;

    private const int MaxDescriptionLength = 300;

    private const int MaxProductCodeLength = 100;

    private const int QuantityScale = 3;

    private const int VatRateScale = 2;

    private const decimal MaxVatRate = 999.99m;

    private const double MaxMagnitude = 1e15;

    private const string MerchantNameField = "MerchantName";
    private const string MerchantAddressField = "MerchantAddress";
    private const string MerchantPhoneNumberField = "MerchantPhoneNumber";
    private const string CountryRegionField = "CountryRegion";
    private const string TransactionDateField = "TransactionDate";
    private const string TransactionTimeField = "TransactionTime";
    private const string SubtotalField = "Subtotal";
    private const string TotalTaxField = "TotalTax";
    private const string TipField = "Tip";
    private const string TotalField = "Total";
    private const string TaxDetailsField = "TaxDetails";
    private const string ItemsField = "Items";
    private const string AmountField = "Amount";
    private const string RateField = "Rate";
    private const string DescriptionField = "Description";
    private const string QuantityField = "Quantity";
    private const string PriceField = "Price";
    private const string TotalPriceField = "TotalPrice";
    private const string ProductCodeField = "ProductCode";

    private static readonly IReadOnlyDictionary<string, DocumentField> NoFields =
        ReadOnlyDictionary<string, DocumentField>.Empty;

    public ExtractedReceipt Map(AnalyzeResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var fields = FieldsOf(result);

        return new ExtractedReceipt
        {
            ReturnWindowDays = ReturnTerms.ReadDays(result.Content),
            Merchant = ReadMerchant(fields),
            MerchantAddress = ReadAddress(fields),
            MerchantPhoneNumber = ReadText(fields, MerchantPhoneNumberField),
            TransactionDate = ReadDate(fields),
            TransactionTime = ReadTime(fields),
            Subtotal = ReadAmount(fields, SubtotalField),
            TotalTax = ReadAmount(fields, TotalTaxField),
            Tip = ReadAmount(fields, TipField),
            Total = ReadAmount(fields, TotalField),
            TaxDetails = ReadTaxDetails(fields),
            Items = ReadItems(fields),
        };
    }

    private static IReadOnlyDictionary<string, DocumentField> FieldsOf(AnalyzeResult result)
    {
        foreach (var document in result.Documents)
        {
            if (document.Fields.Count > 0)
            {
                return document.Fields;
            }
        }

        return NoFields;
    }

    private static ExtractedField<MerchantName>? ReadMerchant(
        IReadOnlyDictionary<string, DocumentField> fields)
    {
        var field = FieldOf(fields, MerchantNameField);

        return field is not null && MerchantName.TryFrom(Text(field), out var name)
            ? ExtractedField<MerchantName>.Extracted(name, Confidence(field), field.Content)
            : null;
    }

    private static ExtractedMerchantAddress? ReadAddress(
        IReadOnlyDictionary<string, DocumentField> fields)
    {
        var addressField = FieldOf(fields, MerchantAddressField);
        var countryField = FieldOf(fields, CountryRegionField);
        var address = addressField?.ValueAddress;

        var street = address is null ? Text(addressField) : NullIfBlank(address.StreetAddress);
        var postalCode = NullIfBlank(address?.PostalCode);
        var city = NullIfBlank(address?.City);
        var countryCode = Text(countryField) ?? NullIfBlank(address?.CountryRegion);

        if (street is null && postalCode is null && city is null && countryCode is null)
        {
            return null;
        }

        return new ExtractedMerchantAddress(
            street,
            postalCode,
            city,
            countryCode,
            Confidence(addressField ?? countryField));
    }

    private static ExtractedField<string>? ReadText(
        IReadOnlyDictionary<string, DocumentField> fields,
        string name)
    {
        var field = FieldOf(fields, name);

        return field is not null && Text(field) is { } text
            ? ExtractedField<string>.Extracted(text, Confidence(field), field.Content)
            : null;
    }

    private static ExtractedField<DateOnly>? ReadDate(IReadOnlyDictionary<string, DocumentField> fields)
    {
        var field = FieldOf(fields, TransactionDateField);

        return field?.ValueDate is { } value
            ? ExtractedField<DateOnly>.Extracted(
                DateOnly.FromDateTime(value.Date),
                Confidence(field),
                field.Content)
            : null;
    }

    private static ExtractedField<TimeOnly>? ReadTime(IReadOnlyDictionary<string, DocumentField> fields)
    {
        var field = FieldOf(fields, TransactionTimeField);

        if (field?.ValueTime is not { } value
            || value < TimeSpan.Zero
            || value >= TimeSpan.FromDays(1))
        {
            return null;
        }

        return ExtractedField<TimeOnly>.Extracted(
            TimeOnly.FromTimeSpan(value),
            Confidence(field),
            field.Content);
    }

    private static ExtractedField<Money>? ReadAmount(
        IReadOnlyDictionary<string, DocumentField> fields,
        string name)
    {
        var field = FieldOf(fields, name);

        return field is not null && ReadMoney(field, out var currencyWasAssumed) is { } money
            ? ExtractedField<Money>.Extracted(
                money,
                WithAssumedCurrency(Confidence(field), currencyWasAssumed),
                field.Content)
            : null;
    }

    private static IReadOnlyList<ExtractedVatDetail> ReadTaxDetails(
        IReadOnlyDictionary<string, DocumentField> fields)
    {
        var entries = FieldOf(fields, TaxDetailsField)?.ValueList;

        if (entries is null || entries.Count is 0)
        {
            return [];
        }

        var details = new List<ExtractedVatDetail>(entries.Count);

        foreach (var entry in entries)
        {
            if (entry.ValueDictionary is not { } parts)
            {
                continue;
            }

            var amountField = FieldOf(parts, AmountField);
            var amount = ReadMoney(amountField, out var currencyWasAssumed);

            if (amount is null)
            {
                continue;
            }

            details.Add(
                new ExtractedVatDetail(
                    ReadRate(FieldOf(parts, RateField)),
                    amount,
                    WithAssumedCurrency(
                        Confidence(entry) ?? Confidence(amountField),
                        currencyWasAssumed)));
        }

        return details;
    }

    private static IReadOnlyList<ExtractedLineItem> ReadItems(
        IReadOnlyDictionary<string, DocumentField> fields)
    {
        var entries = FieldOf(fields, ItemsField)?.ValueList;

        if (entries is null || entries.Count is 0)
        {
            return [];
        }

        var items = new List<ExtractedLineItem>(entries.Count);

        foreach (var entry in entries)
        {
            if (entry.ValueDictionary is not { } parts)
            {
                continue;
            }

            var descriptionField = FieldOf(parts, DescriptionField);

            if (Text(descriptionField) is not { } description)
            {
                continue;
            }

            var unitPrice = ReadMoney(FieldOf(parts, PriceField), out var unitPriceWasAssumed);
            var totalPrice = ReadMoney(FieldOf(parts, TotalPriceField), out var totalPriceWasAssumed);

            items.Add(
                new ExtractedLineItem
                {
                    Description = Truncate(description, MaxDescriptionLength),
                    Quantity = ReadQuantity(FieldOf(parts, QuantityField)),
                    UnitPrice = unitPrice,
                    TotalPrice = totalPrice,
                    ProductCode = Text(FieldOf(parts, ProductCodeField)) is { } code
                        ? Truncate(code, MaxProductCodeLength)
                        : null,

                    Confidence = WithAssumedCurrency(
                        Confidence(entry) ?? Confidence(descriptionField),
                        unitPriceWasAssumed || totalPriceWasAssumed),
                });
        }

        return items;
    }

    private static Money? ReadMoney(DocumentField? field, out bool currencyWasAssumed)
    {
        currencyWasAssumed = false;

        var currency = field?.ValueCurrency;

        if ((currency?.Amount ?? field?.ValueDouble) is not { } reported
            || !TryAmount(reported, out var amount))
        {
            return null;
        }

        var code = Iso4217(currency?.CurrencyCode);
        currencyWasAssumed = code is null;

        return Money.From(amount, code ?? DefaultCurrencyCode);
    }

    private static decimal? ReadRate(DocumentField? field)
    {
        if (field is null)
        {
            return null;
        }

        if ((field.ValueDouble ?? field.ValueInt64) is { } reported)
        {
            if (!double.IsFinite(reported) || Math.Abs(reported) > (double)MaxVatRate)
            {
                return null;
            }

            var typed = (decimal)reported;

            return decimal.Round(
                Math.Abs(typed) <= 1m ? typed * 100m : typed,
                VatRateScale,
                MidpointRounding.AwayFromZero);
        }

        if (Text(field) is not { } printed)
        {
            return null;
        }

        var digits = printed
            .Replace("%", string.Empty, StringComparison.Ordinal)
            .Replace(',', '.')
            .Trim();

        return decimal.TryParse(
            digits,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var rate)
            && Math.Abs(rate) <= MaxVatRate
            ? decimal.Round(rate, VatRateScale, MidpointRounding.AwayFromZero)
            : null;
    }

    private static decimal? ReadQuantity(DocumentField? field)
    {
        if ((field?.ValueDouble ?? field?.ValueInt64) is not { } reported
            || !double.IsFinite(reported)
            || Math.Abs(reported) > MaxMagnitude)
        {
            return null;
        }

        return decimal.Round((decimal)reported, QuantityScale, MidpointRounding.AwayFromZero);
    }

    private static bool TryAmount(double reported, out decimal amount)
    {
        amount = decimal.Zero;

        if (!double.IsFinite(reported) || Math.Abs(reported) > MaxMagnitude)
        {
            return false;
        }

        amount = decimal.Round((decimal)reported, Money.Scale, MidpointRounding.AwayFromZero);

        return true;
    }

    private static decimal? Confidence(DocumentField? field) =>
        field?.Confidence is { } value ? Math.Clamp((decimal)value, 0m, 1m) : null;

    private static decimal? WithAssumedCurrency(decimal? confidence, bool currencyWasAssumed) =>
        !currencyWasAssumed
            ? confidence
            : confidence is { } reported
                ? Math.Min(reported, AssumedCurrencyConfidence)
                : AssumedCurrencyConfidence;

    private static DocumentField? FieldOf(
        IReadOnlyDictionary<string, DocumentField> fields,
        string name) =>
        fields.TryGetValue(name, out var field) ? field : null;

    private static string? Text(DocumentField? field) =>
        NullIfBlank(
            field?.ValueString
            ?? field?.ValuePhoneNumber
            ?? field?.ValueCountryRegion
            ?? field?.Content);

    private static string? Iso4217(string? code)
    {
        var trimmed = NullIfBlank(code);

        return trimmed is { Length: Money.CurrencyCodeLength } && trimmed.All(char.IsAsciiLetter)
            ? trimmed
            : null;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
