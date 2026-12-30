using Kvitton.Application.Common;

namespace Kvitton.Application.Receipts;

public sealed record ProcessedReceiptImage(
    byte[] Content,
    string ContentType,
    int Width,
    int Height,
    byte[]? Thumbnail);

public interface IReceiptImageProcessor
{
    public Result<ProcessedReceiptImage> Process(
        byte[] content,
        ReceiptImageFormat format,
        CancellationToken cancellationToken = default);
}
