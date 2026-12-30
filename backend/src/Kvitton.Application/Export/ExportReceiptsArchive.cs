using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Export;

public sealed record ExportReceiptsArchive(
    Guid UserId,
    ReceiptStatus? Status,
    ReceiptCategoryFilter Category)
    : IRequest<Result<ReceiptArchiveExport>>;

public sealed record ReceiptArchiveExport(string FileName, byte[] Bytes);
