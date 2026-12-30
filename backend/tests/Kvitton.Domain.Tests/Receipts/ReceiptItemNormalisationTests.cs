using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptItemNormalisationTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 25, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly DateTimeOffset ReviewedAt = UploadedAt.AddMinutes(9);

    [Fact]
    public void A_line_a_provider_read_is_given_its_key()
    {
        var receipt = Read();

        Assert.Collection(
            receipt.Items,
            first => Assert.Equal("banan", first.NormalisedName),
            second => Assert.Equal("ägg frigående", second.NormalisedName));
    }

    [Fact]
    public void A_line_a_person_added_during_review_is_given_its_key()
    {
        var receipt = Read();

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                Items = [new ReceiptItemCorrection(null, ReceiptItemValues.From("ARLA SMÖR 500G"))],
            },
            ReviewedAt);

        var line = Assert.Single(receipt.Items);

        Assert.Equal("arla smör", line.NormalisedName);
        Assert.True(line.WasUserCorrected);
    }

    [Fact]
    public void Correcting_a_description_regroups_the_line()
    {
        var receipt = Read();
        var id = receipt.Items[0].Id;

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                Items = [new ReceiptItemCorrection(id, ReceiptItemValues.From("BANAN EKO"))],
            },
            ReviewedAt);

        var line = Assert.Single(receipt.Items);

        Assert.Equal("banan ekologisk", line.NormalisedName);
    }

    [Fact]
    public void Correcting_only_a_price_leaves_the_key_where_it_was()
    {
        var receipt = Read();
        var line = receipt.Items[0];

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                Items =
                [
                    new ReceiptItemCorrection(
                        line.Id,
                        ReceiptItemValues.From(line.Description, totalPrice: 15.90m)),
                ],
            },
            ReviewedAt);

        Assert.Equal("banan", Assert.Single(receipt.Items).NormalisedName);
    }

    [Fact]
    public void A_line_whose_description_is_only_a_size_keeps_the_description_and_gets_no_key()
    {
        var receipt = Processing();

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Items = [new(ReceiptItemValues.From("500 G"), 0.31m)],
            },
            ReadAt);

        var line = Assert.Single(receipt.Items);

        Assert.Equal("500 G", line.Description);
        Assert.Null(line.NormalisedName);
    }

    [Fact]
    public void Two_receipts_from_two_months_group_on_one_key()
    {
        var january = Processing();
        var june = Processing();

        january.RecordExtraction(
            new ReceiptReading { Items = [new(ReceiptItemValues.From("ARLA MELLANMJÖLK 1,5L"), 0.98m)] },
            ReadAt);
        june.RecordExtraction(
            new ReceiptReading { Items = [new(ReceiptItemValues.From("Arla Mellanmj 1.5 l"), 0.96m)] },
            ReadAt);

        Assert.Equal(january.Items[0].NormalisedName, june.Items[0].NormalisedName);
        Assert.Equal("arla mellanmjölk", january.Items[0].NormalisedName);
    }

    private static Receipt Processing()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        receipt.Queue(UploadedAt.AddSeconds(1));
        receipt.BeginProcessing(UploadedAt.AddSeconds(2));

        return receipt;
    }

    private static Receipt Read()
    {
        var receipt = Processing();

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("WILLY:S"), 0.971m),
                Items =
                [
                    new(ReceiptItemValues.From("BANAN", quantity: 1.24m, totalPrice: 14.90m), 0.94m),
                    new(ReceiptItemValues.From("ÄGG FRIGÅENDE 12P", totalPrice: 38.51m), 0.91m),
                ],
            },
            ReadAt);
        receipt.CompleteExtraction(ReadAt.AddSeconds(1));

        return receipt;
    }
}
