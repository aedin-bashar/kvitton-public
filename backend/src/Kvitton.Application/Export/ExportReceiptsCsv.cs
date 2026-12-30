using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Export;

public sealed record ExportReceiptsCsv(
    Guid UserId,
    ReceiptStatus? Status,
    ReceiptCategoryFilter Category)
    : IRequest<Result<ReceiptCsvExport>>;

public sealed record ReceiptCsvExport(string FileName, string Csv);
