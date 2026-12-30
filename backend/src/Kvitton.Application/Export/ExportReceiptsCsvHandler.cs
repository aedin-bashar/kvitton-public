using System.Globalization;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsCsvHandler
    : IRequestHandler<ExportReceiptsCsv, Result<ReceiptCsvExport>>
{
    private readonly IReceiptExportReadModel _receipts;
    private readonly ICategoryRepository _categories;
    private readonly IClock _clock;

    public ExportReceiptsCsvHandler(
        IReceiptExportReadModel receipts,
        ICategoryRepository categories,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _categories = categories;
        _clock = clock;
    }

    public async Task<Result<ReceiptCsvExport>> HandleAsync(
        ExportReceiptsCsv request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rows = await _receipts
            .ReadForExportAsync(request.UserId, request.Status, request.Category, cancellationToken)
            .ConfigureAwait(false);

        var categories = await _categories
            .ListForAsync(request.UserId, includeRetired: true, cancellationToken)
            .ConfigureAwait(false);

        var names = categories.ToDictionary(category => category.Id, category => category.NameSv);

        var csv = ReceiptCsvWriter.Write(rows, names);

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"kvitton-export-{today:yyyy-MM-dd}.csv");

        return Result<ReceiptCsvExport>.Success(new ReceiptCsvExport(fileName, csv));
    }
}
