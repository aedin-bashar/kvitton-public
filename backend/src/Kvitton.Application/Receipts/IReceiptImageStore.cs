using Kvitton.Application.Common;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record NewReceiptImage(
    ReceiptId ReceiptId,
    byte[] Content,
    string ContentType,
    string? OriginalFileName,
    int? Width,
    int? Height,
    byte[]? Thumbnail,
    DateTimeOffset UploadedAtUtc);

public sealed class ReceiptImageContent : IAsyncDisposable
{
    public ReceiptImageContent(
        Stream content,
        string contentType,
        long contentLength,
        FileHash fileHash)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(fileHash);
        ArgumentOutOfRangeException.ThrowIfNegative(contentLength);

        Content = content;
        ContentType = contentType;
        ContentLength = contentLength;
        FileHash = fileHash;
    }

    public Stream Content { get; }

    public string ContentType { get; }

    public long ContentLength { get; }

    public FileHash FileHash { get; }

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

public interface IReceiptImageStore
{
    public void Add(NewReceiptImage image);

    public Task<ReceiptImageContent?> OpenAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<ReceiptImageContent?> OpenThumbnailAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default);
}
