using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

internal sealed class GetVatInsightsHandler : IRequestHandler<GetVatInsights, Result<VatInsightsView>>
{
    private readonly IVatInsightsReadModel _vat;
    private readonly IClock _clock;

    public GetVatInsightsHandler(IVatInsightsReadModel vat, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(vat);
        ArgumentNullException.ThrowIfNull(clock);

        _vat = vat;
        _clock = clock;
    }

    public async Task<Result<VatInsightsView>> HandleAsync(
        GetVatInsights request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var period = request.From is { } from && request.To is { } to
            ? new SpendingPeriod(from, to)

            : SpendingPeriod.MonthOf(DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));

        var receipts = await _vat
            .ReadReceiptsAsync(
                request.UserId,
                period.From,
                period.To,
                request.BusinessOnly,
                cancellationToken)
            .ConfigureAwait(false);

        var lines = await _vat
            .ReadRateLinesAsync(
                request.UserId,
                period.From,
                period.To,
                request.BusinessOnly,
                cancellationToken)
            .ConfigureAwait(false);

        var withBreakdown = lines.Select(line => line.ReceiptId).ToHashSet();

        var rates = Rates(lines);

        var totalVat = rates.Sum(slice => slice.Amount);

        var unbrokenReceipts = receipts
            .Where(row => row.TotalTax is not null && !withBreakdown.Contains(row.ReceiptId))
            .ToArray();

        return new VatInsightsView(
            period.From,
            period.To,
            request.BusinessOnly,
            SingleCurrency(receipts),
            totalVat,
            receipts.Sum(row => row.Tip ?? decimal.Zero),
            receipts.Count,
            receipts.Count(row => row.TotalTax is not null || withBreakdown.Contains(row.ReceiptId)),
            receipts.Count(row => withBreakdown.Contains(row.ReceiptId)),
            unbrokenReceipts.Length,
            unbrokenReceipts.Sum(row => row.TotalTax ?? decimal.Zero),
            rates);
    }

    private static IReadOnlyList<VatRateBreakdown> Rates(IReadOnlyList<VatRateLineRow> lines)
    {
        var rated = lines
            .Where(line => line.Rate is not null)
            .GroupBy(line => line.Rate!.Value)
            .Select(group => new VatRateBreakdown(
                group.Key,
                group.Sum(line => line.Amount),
                group.Select(line => line.ReceiptId).Distinct().Count(),
                group.Count()))
            .OrderByDescending(slice => slice.Rate);

        var unrated = lines
            .Where(line => line.Rate is null)
            .ToArray();

        var slices = rated.ToList();

        if (unrated.Length != 0)
        {
            slices.Add(new VatRateBreakdown(
                null,
                unrated.Sum(line => line.Amount),
                unrated.Select(line => line.ReceiptId).Distinct().Count(),
                unrated.Length));
        }

        return slices;
    }

    private static string? SingleCurrency(IReadOnlyList<VatReceiptRow> rows)
    {
        var codes = rows
            .Select(row => row.CurrencyCode)
            .Where(code => code is not null)
            .Select(code => code!)
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToArray();

        return codes.Length == 1 ? codes[0] : null;
    }
}
