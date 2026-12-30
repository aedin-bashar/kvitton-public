using System.Buffers.Binary;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class FakeReceiptAnalyzerTests
{
    private const string Jpeg = "image/jpeg";

    private readonly FakeReceiptAnalyzer _analyzer = new();

    [Fact]
    public async Task It_always_succeeds()
    {
        foreach (var receiptId in Ids(200))
        {
            var result = await AnalyseAsync(receiptId);

            Assert.Equal(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
            Assert.NotNull(result.Extraction);
        }
    }

    [Fact]
    public async Task The_same_receipt_reads_the_same_way_every_time()
    {
        var receiptId = ReceiptId.New();

        var first = await AnalyseAsync(receiptId);
        var second = await AnalyseAsync(receiptId);

        Assert.Equal(first.Extraction!.Merchant, second.Extraction!.Merchant);
        Assert.Equal(first.Extraction.Total, second.Extraction.Total);
        Assert.Equal(first.Extraction.TransactionDate, second.Extraction.TransactionDate);
        Assert.Equal(first.Extraction.Items, second.Extraction.Items);
        Assert.Equal(first.ProviderOperationId, second.ProviderOperationId);
    }

    [Fact]
    public async Task Different_receipts_get_different_readings()
    {
        var readings = new List<(string Merchant, DateOnly? Day)>();

        foreach (var receiptId in Ids(300))
        {
            var extraction = (await AnalyseAsync(receiptId)).Extraction!;

            readings.Add((extraction.Merchant!.Value.Value, extraction.TransactionDate?.Value));
        }

        Assert.Equal(
            SwedishSampleReceipts.Count,
            readings.Select(reading => reading.Merchant).Distinct().Count());

        Assert.True(readings.Select(reading => reading.Day).Distinct().Count() > 100);
    }

    [Fact]
    public async Task Every_date_it_reads_falls_in_the_window_the_samples_are_spread_over()
    {
        var earliest = SwedishSampleReceipts.AnchorDate.AddDays(
            -(SwedishSampleReceipts.DateSpreadDays - 1));

        foreach (var receiptId in Ids(300))
        {
            var date = (await AnalyseAsync(receiptId)).Extraction!.TransactionDate?.Value;

            if (date is not null)
            {
                Assert.InRange(date.Value, earliest, SwedishSampleReceipts.AnchorDate);
            }
        }
    }

    [Fact]
    public async Task It_neither_reads_the_image_nor_closes_it()
    {
        using var content = new MemoryStream([1, 2, 3, 4]);

        await _analyzer.AnalyzeAsync(new ReceiptAnalysisRequest(ReceiptId.New(), content, Jpeg));

        Assert.True(content.CanRead);
        Assert.Equal(0, content.Position);
    }

    [Fact]
    public async Task It_reports_an_operation_id_naming_the_receipt_and_the_fake()
    {
        var receiptId = ReceiptId.New();

        var result = await AnalyseAsync(receiptId);

        Assert.Equal(
            FakeReceiptAnalyzer.OperationIdPrefix + receiptId.Value.ToString("n"),
            result.ProviderOperationId);
    }

    [Fact]
    public async Task Cancellation_is_not_a_failed_reading()
    {
        using var content = new MemoryStream();
        using var cancellation = new CancellationTokenSource();

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _analyzer.AnalyzeAsync(
                new ReceiptAnalysisRequest(ReceiptId.New(), content, Jpeg),
                cancellation.Token));
    }

    [Fact]
    public async Task It_refuses_to_be_asked_about_nothing() =>
        await Assert.ThrowsAsync<ArgumentNullException>(() => _analyzer.AnalyzeAsync(null!));

    private Task<ReceiptAnalysisResult> AnalyseAsync(ReceiptId receiptId)
    {
        var content = new MemoryStream();

        return _analyzer.AnalyzeAsync(new ReceiptAnalysisRequest(receiptId, content, Jpeg));
    }

    private static IEnumerable<ReceiptId> Ids(int count)
    {
        for (var n = 1; n <= count; n++)
        {
            var bytes = new byte[16];

            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(0, 8), Mix((ulong)n));
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(8), Mix((ulong)n + 0x9E37_79B9_7F4A_7C15UL));

            yield return new ReceiptId(new Guid(bytes));
        }
    }

    private static ulong Mix(ulong value)
    {
        value ^= value >> 30;
        value *= 0xBF58_476D_1CE4_E5B9UL;
        value ^= value >> 27;
        value *= 0x94D0_49BB_1331_11EBUL;

        return value ^ (value >> 31);
    }
}
