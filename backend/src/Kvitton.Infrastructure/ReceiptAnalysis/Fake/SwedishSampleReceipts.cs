using System.Buffers.Binary;
using System.Globalization;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.ReceiptAnalysis.Fake;

internal static class SwedishSampleReceipts
{
    internal static readonly DateOnly AnchorDate = new(2026, 6, 30);

    internal const int DateSpreadDays = 180;

    private const string Sek = "SEK";

    private static readonly Func<DateOnly, ExtractedReceipt>[] Samples =
    [
        IcaMaxi,
        CircleK,
        EspressoHouse,
        Systembolaget,
        Elgiganten,

        _ => FadedPressbyran(),
    ];

    internal static int Count => Samples.Length;

    internal static ExtractedReceipt For(ReceiptId receiptId)
    {
        Span<byte> bytes = stackalloc byte[16];

        _ = receiptId.Value.TryWriteBytes(bytes);

        var sampleSeed = BinaryPrimitives.ReadUInt64LittleEndian(bytes[..8]);
        var dateSeed = BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]);

        var index = (int)(sampleSeed % (ulong)Samples.Length);
        var daysBack = (int)(dateSeed % DateSpreadDays);

        return Sample(index, AnchorDate.AddDays(-daysBack));
    }

    internal static ExtractedReceipt Sample(int index, DateOnly transactionDate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Samples.Length);

        return Samples[index](transactionDate);
    }

    private static ExtractedReceipt IcaMaxi(DateOnly transactionDate) => new()
    {
        Merchant = Merchant("ICA Maxi Stormarknad Höganäs", 0.99m),
        MerchantAddress = new ExtractedMerchantAddress(
            "Väsbyvägen 2",
            "263 62",
            "Höganäs",
            "SE",
            0.96m),
        MerchantPhoneNumber = Phone("042-33 77 00", 0.94m),
        TransactionDate = Date(transactionDate, 0.98m),
        TransactionTime = Time(17, 42, 0.96m),

        Subtotal = Amount(189.42m, 0.97m),
        TotalTax = Amount(32.38m, 0.97m),
        Total = Amount(221.80m, 0.99m),
        TaxDetails =
        [
            Vat(12.00m, 13.82m, 0.96m),
            Vat(25.00m, 18.56m, 0.96m),
        ],
        Items =
        [
            Item("ARLA MELLANMJÖLK 1,5L", 2m, 18.50m, 37.00m, 0.98m, "7310865004703"),
            Item("HAVREGRYN 1KG", 1m, 22.90m, 22.90m, 0.97m, "7318690099123"),
            Item("BANAN KRAV", 1.24m, 27.90m, 34.60m, 0.95m),
            Item("KAVLI MJUKOST RÄKOST", 1m, 34.50m, 34.50m, 0.97m),
            Item("LAMBI TOAPAPPER 8P", 1m, 59.90m, 59.90m, 0.98m),
            Item("YES DISKMEDEL 450ML", 1m, 32.90m, 32.90m, 0.96m),
        ],
    };

    private static ExtractedReceipt CircleK(DateOnly transactionDate) => new()
    {
        Merchant = Merchant("Circle K Kungsgatan", 0.97m),
        MerchantAddress = new ExtractedMerchantAddress(
            "Kungsgatan 44",
            "111 35",
            "Stockholm",
            "SE",
            0.93m),
        TransactionDate = Date(transactionDate, 0.97m),
        TransactionTime = Time(7, 14, 0.95m),
        Subtotal = Amount(583.68m, 0.96m),
        TotalTax = Amount(145.92m, 0.96m),
        Total = Amount(729.60m, 0.98m),
        TaxDetails = [Vat(25.00m, 145.92m, 0.95m)],
        Items = [Item("MILES BENSIN 95", 38.42m, 18.99m, 729.60m, 0.93m)],
    };

    private static ExtractedReceipt EspressoHouse(DateOnly transactionDate) => new()
    {
        Merchant = Merchant("Espresso House Nordstan", 0.88m),
        MerchantAddress = new ExtractedMerchantAddress(
            "Nordstadstorget 6",
            "411 05",
            "Göteborg",
            "SE",
            0.87m),
        TransactionDate = Date(transactionDate, 0.95m),
        TransactionTime = Time(9, 26, 0.92m),
        Subtotal = Amount(72.32m, 0.91m),
        TotalTax = Amount(8.68m, 0.90m),

        Tip = Amount(4.00m, 0.62m),
        Total = Amount(85.00m, 0.94m),
        TaxDetails = [Vat(12.00m, 8.68m, 0.89m)],
        Items =
        [
            Item("CAPPUCCINO LARGE", 1m, 49.00m, 49.00m, 0.93m),
            Item("KANELBULLE", 1m, 32.00m, 32.00m, 0.90m),
        ],
    };

    private static ExtractedReceipt Systembolaget(DateOnly transactionDate) => new()
    {
        Merchant = Merchant("Systembolaget Söder", 0.98m),
        MerchantAddress = new ExtractedMerchantAddress(
            "Folkungagatan 44",
            "116 22",
            "Stockholm",
            "SE",
            0.95m),
        TransactionDate = Date(transactionDate, 0.97m),
        TransactionTime = Time(16, 5, 0.94m),
        Subtotal = Amount(184.32m, 0.96m),
        TotalTax = Amount(46.08m, 0.96m),
        Total = Amount(230.40m, 0.98m),
        TaxDetails = [Vat(25.00m, 46.08m, 0.95m)],
        Items =
        [
            Item("RIOJA CRIANZA 2022", 1m, 129.00m, 129.00m, 0.94m, "2244101"),
            Item("BROOKLYN LAGER 33CL", 6m, 16.90m, 101.40m, 0.92m, "1160406"),
        ],
    };

    private static ExtractedReceipt Elgiganten(DateOnly transactionDate) => new()
    {
        Merchant = Merchant("Elgiganten Bromma", 0.97m),
        MerchantAddress = new ExtractedMerchantAddress(
            "Ulvsundavägen 189",
            "168 67",
            "Bromma",
            "SE",
            0.94m),
        MerchantPhoneNumber = Phone("0771-11 22 33", 0.91m),
        TransactionDate = Date(transactionDate, 0.96m),
        TransactionTime = Time(13, 28, 0.93m),
        Subtotal = Amount(525.60m, 0.95m),
        TotalTax = Amount(131.40m, 0.95m),
        Total = Amount(657.00m, 0.98m),
        TaxDetails = [Vat(25.00m, 131.40m, 0.94m)],
        Items =
        [
            Item("ANKER POWERCORE 10000", 1m, 399.00m, 399.00m, 0.95m, "552041"),
            Item("USB-C KABEL 2M", 2m, 129.00m, 258.00m, 0.91m, "418772"),
        ],
    };

    private static ExtractedReceipt FadedPressbyran() => new()
    {
        Merchant = Merchant("PRESSBYRÅN", 0.61m),
        Total = Amount(46.00m, 0.58m),
        Items = [Item("VARA", quantity: null, unitPrice: null, 46.00m, 0.42m)],
    };

    private static ExtractedField<MerchantName> Merchant(string name, decimal confidence) =>
        ExtractedField<MerchantName>.Extracted(MerchantName.From(name), confidence, name);

    private static ExtractedField<string> Phone(string number, decimal confidence) =>
        ExtractedField<string>.Extracted(number, confidence, number);

    private static ExtractedField<DateOnly> Date(DateOnly date, decimal confidence) =>
        ExtractedField<DateOnly>.Extracted(
            date,
            confidence,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static ExtractedField<TimeOnly> Time(int hour, int minute, decimal confidence)
    {
        var time = new TimeOnly(hour, minute);

        return ExtractedField<TimeOnly>.Extracted(
            time,
            confidence,
            time.ToString("HH\\:mm", CultureInfo.InvariantCulture));
    }

    private static ExtractedField<Money> Amount(decimal amount, decimal confidence) =>
        ExtractedField<Money>.Extracted(Money.From(amount, Sek), confidence, Printed(amount));

    private static ExtractedVatDetail Vat(decimal rate, decimal amount, decimal confidence) =>
        new(rate, Money.From(amount, Sek), confidence);

    private static ExtractedLineItem Item(
        string description,
        decimal? quantity,
        decimal? unitPrice,
        decimal totalPrice,
        decimal confidence,
        string? productCode = null) =>
        new()
        {
            Description = description,
            Quantity = quantity,
            UnitPrice = unitPrice is null ? null : Money.From(unitPrice.Value, Sek),
            TotalPrice = Money.From(totalPrice, Sek),
            ProductCode = productCode,
            Confidence = confidence,
        };

    private static string Printed(decimal amount) =>
        amount.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
}
