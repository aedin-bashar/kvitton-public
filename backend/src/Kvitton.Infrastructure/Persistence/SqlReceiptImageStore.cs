using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlReceiptImageStore : IReceiptImageStore
{
    internal const string ThumbnailContentType = "image/jpeg";

    private readonly KvittonDbContext _context;

    public SqlReceiptImageStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(NewReceiptImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(image.Content);

        if (image.Content.Length == 0)
        {
            throw new ArgumentException("A receipt image cannot be empty.", nameof(image));
        }

        _context.Set<ReceiptImage>().Add(new ReceiptImage
        {
            ReceiptId = image.ReceiptId,
            Content = image.Content,
            ContentType = image.ContentType,
            OriginalFileName = image.OriginalFileName,

            FileSizeBytes = image.Content.Length,
            FileHash = FileHash.Compute(image.Content),

            Width = image.Width,
            Height = image.Height,
            ThumbnailContent = image.Thumbnail,
            UploadedAtUtc = image.UploadedAtUtc,
        });
    }

    public async Task<ReceiptImageContent?> OpenAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var stored = await FullImageQuery(_context, receiptId, userId)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return Open(stored);
    }

    public async Task<ReceiptImageContent?> OpenThumbnailAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var stored = await ThumbnailQuery(_context, receiptId, userId)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return Open(stored);
    }

    internal static IQueryable<StoredImage> FullImageQuery(
        KvittonDbContext context,
        ReceiptId receiptId,
        Guid userId) =>
        OwnedImages(context, receiptId, userId)
            .Select(image => new StoredImage(image.Content, image.ContentType, image.FileHash));

    internal static IQueryable<StoredImage> ThumbnailQuery(
        KvittonDbContext context,
        ReceiptId receiptId,
        Guid userId) =>
        OwnedImages(context, receiptId, userId)
            .Select(image => new StoredImage(image.ThumbnailContent, ThumbnailContentType, image.FileHash));

    internal static ReceiptImageContent? Open(StoredImage? stored) =>
        stored?.Content is null
            ? null
            : new ReceiptImageContent(
                new MemoryStream(stored.Content, writable: false),
                stored.ContentType,
                stored.Content.Length,
                stored.FileHash);

    private static IQueryable<ReceiptImage> OwnedImages(
        KvittonDbContext context,
        ReceiptId receiptId,
        Guid userId) =>
        context.Receipts
            .Where(receipt => receipt.Id == receiptId && receipt.UserId == userId)
            .Join(
                context.Set<ReceiptImage>(),
                receipt => receipt.Id,
                image => image.ReceiptId,
                (_, image) => image);

    internal sealed record StoredImage(byte[]? Content, string ContentType, FileHash FileHash);
}
