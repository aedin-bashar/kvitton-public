using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class SqlReceiptImageStoreTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03];
    private static readonly byte[] Thumbnail = [0xFF, 0xD8, 0xFF, 0xDB, 0x09];

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static NewReceiptImage NewImage(byte[]? content = null) =>
        new(
            ReceiptId.New(),
            content ?? Jpeg,
            "image/jpeg",
            "kvitto.jpg",
            Width: 1024,
            Height: 1536,
            Thumbnail,
            new DateTimeOffset(2026, 8, 2, 11, 30, 0, TimeSpan.Zero));

    private static ReceiptImage Stage(KvittonDbContext context, NewReceiptImage image)
    {
        new SqlReceiptImageStore(context).Add(image);

        return context.ChangeTracker.Entries<ReceiptImage>().Single().Entity;
    }

    [Fact]
    public void An_image_is_staged_and_not_written()
    {
        using var context = CreateContext();

        new SqlReceiptImageStore(context).Add(NewImage());

        var entry = Assert.Single(context.ChangeTracker.Entries<ReceiptImage>());
        Assert.Equal(EntityState.Added, entry.State);
    }

    [Fact]
    public void The_size_and_the_hash_describe_the_bytes_being_stored()
    {
        using var context = CreateContext();

        var image = NewImage();
        var stored = Stage(context, image);

        Assert.Equal(image.Content.Length, stored.FileSizeBytes);
        Assert.Equal(FileHash.Compute(image.Content), stored.FileHash);
        Assert.Same(image.Content, stored.Content);
    }

    [Fact]
    public void Different_bytes_hash_differently()
    {
        using var context = CreateContext();

        var first = Stage(context, NewImage());

        using var second = CreateContext();
        var other = Stage(second, NewImage(content: [.. Jpeg, 0x04]));

        Assert.NotEqual(first.FileHash, other.FileHash);
    }

    [Fact]
    public void Everything_the_caller_decided_is_stored_as_it_was_given()
    {
        using var context = CreateContext();

        var image = NewImage();
        var stored = Stage(context, image);

        Assert.Equal(image.ReceiptId, stored.ReceiptId);
        Assert.Equal(image.ContentType, stored.ContentType);
        Assert.Equal(image.OriginalFileName, stored.OriginalFileName);
        Assert.Equal(image.Width, stored.Width);
        Assert.Equal(image.Height, stored.Height);
        Assert.Equal(image.Thumbnail, stored.ThumbnailContent);
        Assert.Equal(image.UploadedAtUtc, stored.UploadedAtUtc);
    }

    [Fact]
    public void An_image_that_could_not_be_thumbnailed_is_still_stored()
    {
        using var context = CreateContext();

        var stored = Stage(context, NewImage() with { Thumbnail = null });

        Assert.Null(stored.ThumbnailContent);
        Assert.NotEmpty(stored.Content);
    }

    [Fact]
    public void An_image_with_no_bytes_is_refused_as_a_programming_error()
    {
        using var context = CreateContext();

        var store = new SqlReceiptImageStore(context);

        Assert.Throws<ArgumentException>(() => store.Add(NewImage(content: [])));
        Assert.Throws<ArgumentNullException>(() => store.Add(null!));
        Assert.Empty(context.ChangeTracker.Entries<ReceiptImage>());
    }

    [Fact]
    public void Reading_an_image_is_scoped_to_the_receipt_and_its_owner()
    {
        using var context = CreateContext();

        var sql = SqlReceiptImageStore
            .FullImageQuery(context, ReceiptId.New(), Guid.NewGuid())
            .ToQueryString();

        Assert.Contains("[Receipts]", sql, StringComparison.Ordinal);
        Assert.Contains("[UserId] = @", sql, StringComparison.Ordinal);
        Assert.Contains("[Id] = @", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_a_thumbnail_is_scoped_the_same_way()
    {
        using var context = CreateContext();

        var sql = SqlReceiptImageStore
            .ThumbnailQuery(context, ReceiptId.New(), Guid.NewGuid())
            .ToQueryString();

        Assert.Contains("[Receipts]", sql, StringComparison.Ordinal);
        Assert.Contains("[UserId] = @", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Neither_read_can_reach_a_deleted_receipt()
    {
        using var context = CreateContext();

        Assert.Contains(
            "[DeletedAtUtc] IS NULL",
            SqlReceiptImageStore.FullImageQuery(context, ReceiptId.New(), Guid.NewGuid()).ToQueryString(),
            StringComparison.Ordinal);

        Assert.Contains(
            "[DeletedAtUtc] IS NULL",
            SqlReceiptImageStore.ThumbnailQuery(context, ReceiptId.New(), Guid.NewGuid()).ToQueryString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_the_image_selects_no_thumbnail()
    {
        using var context = CreateContext();

        var sql = SqlReceiptImageStore
            .FullImageQuery(context, ReceiptId.New(), Guid.NewGuid())
            .ToQueryString();

        Assert.Contains("[Content]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[ThumbnailContent]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_the_thumbnail_selects_no_image()
    {
        using var context = CreateContext();

        var sql = SqlReceiptImageStore
            .ThumbnailQuery(context, ReceiptId.New(), Guid.NewGuid())
            .ToQueryString();

        Assert.Contains("[ThumbnailContent]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_that_is_read_is_tracked()
    {
        using var context = CreateContext();

        Assert.Null(context.Model.FindEntityType(typeof(SqlReceiptImageStore.StoredImage)));
    }

    [Fact]
    public void Nothing_to_serve_reads_as_nothing_found()
    {
        Assert.Null(SqlReceiptImageStore.Open(stored: null));

        Assert.Null(SqlReceiptImageStore.Open(
            new SqlReceiptImageStore.StoredImage(null, "image/jpeg", FileHash.Compute(Jpeg))));
    }

    [Fact]
    public void What_is_opened_is_the_stored_bytes_and_what_describes_them()
    {
        var hash = FileHash.Compute(Jpeg);

        var opened = SqlReceiptImageStore.Open(new SqlReceiptImageStore.StoredImage(Jpeg, "image/png", hash));

        Assert.NotNull(opened);

        using var buffer = new MemoryStream();
        opened.Content.CopyTo(buffer);

        Assert.Equal(Jpeg, buffer.ToArray());
        Assert.Equal(Jpeg.Length, opened.ContentLength);
        Assert.Equal("image/png", opened.ContentType);

        Assert.Equal(hash, opened.FileHash);
    }

    [Fact]
    public void The_stream_that_is_handed_out_cannot_be_written_to()
    {
        var opened = SqlReceiptImageStore.Open(
            new SqlReceiptImageStore.StoredImage(Jpeg, "image/jpeg", FileHash.Compute(Jpeg)));

        Assert.NotNull(opened);

        Assert.False(opened.Content.CanWrite);
        Assert.True(opened.Content.CanRead);
    }

    [Fact]
    public async Task Opening_gives_the_caller_something_to_dispose()
    {
        var opened = SqlReceiptImageStore.Open(
            new SqlReceiptImageStore.StoredImage(Jpeg, "image/jpeg", FileHash.Compute(Jpeg)));

        Assert.NotNull(opened);

        await opened.DisposeAsync();

        Assert.False(opened.Content.CanRead);
    }

    [Fact]
    public void A_thumbnail_is_served_as_the_jpeg_the_spec_says_it_is()
    {
        Assert.Equal("image/jpeg", SqlReceiptImageStore.ThumbnailContentType);
    }
}
