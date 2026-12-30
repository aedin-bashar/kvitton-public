using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.Persistence.Entities;

public class ReceiptImage
{
    public Guid Id { get; set; }

    public ReceiptId ReceiptId { get; set; }

    public byte[] Content { get; set; } = [];

    public string ContentType { get; set; } = string.Empty;

    public string? OriginalFileName { get; set; }

    public int FileSizeBytes { get; set; }

    public int? Width { get; set; }

    public int? Height { get; set; }

    public FileHash FileHash { get; set; } = null!;

    public byte[]? ThumbnailContent { get; set; }

    public DateTimeOffset UploadedAtUtc { get; set; }
}
