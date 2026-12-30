using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;

namespace Kvitton.Application.Export;

public sealed record ExportReceiptsPdf(Guid UserId, DateOnly? From, DateOnly? To)
    : IRequest<Result<ReceiptPdfExport>>;

public sealed record ReceiptPdfExport(string FileName, byte[] Bytes);
