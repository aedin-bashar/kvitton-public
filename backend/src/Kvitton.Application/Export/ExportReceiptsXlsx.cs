using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Export;

public sealed record ExportReceiptsXlsx(
    Guid UserId,
    ReceiptStatus? Status,
    ReceiptCategoryFilter Category)
    : IRequest<Result<ReceiptXlsxExport>>;

public sealed record ReceiptXlsxExport(string FileName, byte[] Bytes);
