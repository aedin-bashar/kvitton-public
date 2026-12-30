using System.Globalization;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsPdfHandler
    : IRequestHandler<ExportReceiptsPdf, Result<ReceiptPdfExport>>
{
    private readonly IDispatcher _dispatcher;
    private readonly ISpendingPeriodReader _periods;

    public ExportReceiptsPdfHandler(IDispatcher dispatcher, ISpendingPeriodReader periods)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(periods);

        _dispatcher = dispatcher;
        _periods = periods;
    }

    public async Task<Result<ReceiptPdfExport>> HandleAsync(
        ExportReceiptsPdf request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var period = request.From is { } from && request.To is { } to
            ? new SpendingPeriod(from, to)
            : await _periods.ReadPeriodAsync(request.UserId, cancellationToken).ConfigureAwait(false);

        if (period is null)
        {
            return Result<ReceiptPdfExport>.Success(new ReceiptPdfExport(
                "kvitton-periodrapport-alla.pdf",
                ReceiptPeriodReportPdfWriter.WriteEmpty()));
        }

        var summary = await _dispatcher
            .SendAsync(
                new GetSpendingSummary(request.UserId, period.From, period.To),
                cancellationToken)
            .ConfigureAwait(false);

        if (summary.IsFailure)
        {
            return Result<ReceiptPdfExport>.Failure(summary.Error);
        }

        var categories = await _dispatcher
            .SendAsync(
                new GetSpendingByCategory(request.UserId, period.From, period.To),
                cancellationToken)
            .ConfigureAwait(false);

        if (categories.IsFailure)
        {
            return Result<ReceiptPdfExport>.Failure(categories.Error);
        }

        var vat = await _dispatcher
            .SendAsync(
                new GetVatInsights(request.UserId, period.From, period.To, BusinessOnly: false),
                cancellationToken)
            .ConfigureAwait(false);

        if (vat.IsFailure)
        {
            return Result<ReceiptPdfExport>.Failure(vat.Error);
        }

        var merchants = await _dispatcher
            .SendAsync(
                new GetSpendingByMerchant(
                    request.UserId,
                    period.From,
                    period.To,
                    GetSpendingByMerchant.DefaultTop),
                cancellationToken)
            .ConfigureAwait(false);

        if (merchants.IsFailure)
        {
            return Result<ReceiptPdfExport>.Failure(merchants.Error);
        }

        var bytes = ReceiptPeriodReportPdfWriter.Write(
            period,
            summary.Value,
            categories.Value,
            vat.Value,
            merchants.Value,
            compare: request.From.HasValue);

        var fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"kvitton-periodrapport-{period.From:yyyy-MM-dd}_{period.To:yyyy-MM-dd}.pdf");

        return Result<ReceiptPdfExport>.Success(new ReceiptPdfExport(fileName, bytes));
    }
}
