using System.Globalization;
using System.Text;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsArchiveHandler
    : IRequestHandler<ExportReceiptsArchive, Result<ReceiptArchiveExport>>
{
    private readonly IReceiptExportReadModel _receipts;
    private readonly IReceiptImageStore _images;
    private readonly ICategoryRepository _categories;
    private readonly IClock _clock;

    public ExportReceiptsArchiveHandler(
        IReceiptExportReadModel receipts,
        IReceiptImageStore images,
        ICategoryRepository categories,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _images = images;
        _categories = categories;
        _clock = clock;
    }

    public async Task<Result<ReceiptArchiveExport>> HandleAsync(
        ExportReceiptsArchive request,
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

        var imagePaths = new Dictionary<ReceiptId, string>();
        var images = new List<ReceiptArchiveImage>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var receipt in rows)
        {
            await using var content = await _images
                .OpenAsync(receipt.ReceiptId, request.UserId, cancellationToken)
                .ConfigureAwait(false);

            if (content is null)
            {
                continue;
            }

            var bytes = await ReadAllAsync(content.Content, cancellationToken).ConfigureAwait(false);
            var name = UniqueName(receipt, content.ContentType, usedNames);
            var path = $"{ReceiptArchiveWriter.ImageFolder}/{name}";

            imagePaths[receipt.ReceiptId] = path;
            images.Add(new ReceiptArchiveImage(path, bytes));
        }

        var manifest = ReceiptArchiveManifestWriter.Write(rows, names, imagePaths);
        var zip = ReceiptArchiveWriter.Write(manifest, images);

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"kvitton-arkiv-{today:yyyy-MM-dd}.zip");

        return Result<ReceiptArchiveExport>.Success(new ReceiptArchiveExport(fileName, zip));
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream memory)
        {
            return memory.ToArray();
        }

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        return buffer.ToArray();
    }

    private static string UniqueName(
        ReceiptExportRow receipt,
        string contentType,
        HashSet<string> used)
    {
        var date = receipt.TransactionDate is { } day
            ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "utan-datum";

        var shop = Slug(receipt.MerchantName);
        var stem = shop is null ? date : $"{date}_{shop}";
        var id8 = receipt.ReceiptId.Value.ToString("N")[..8];
        var extension = Extension(contentType);

        var name = $"{stem}_{id8}.{extension}";
        var attempt = 2;

        while (!used.Add(name))
        {
            name = $"{stem}_{id8}-{attempt}.{extension}";
            attempt++;
        }

        return name;
    }

    private static string? Slug(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);
        var pendingHyphen = false;

        foreach (var character in value)
        {
            var folded = char.ToLowerInvariant(character) switch
            {
                'å' or 'ä' => 'a',
                'ö' => 'o',
                var other => other,
            };

            if (folded is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (pendingHyphen && builder.Length > 0)
                {
                    builder.Append('-');
                }

                builder.Append(folded);
                pendingHyphen = false;
            }
            else
            {
                pendingHyphen = true;
            }
        }

        var slug = builder.ToString();

        if (slug.Length > 40)
        {
            slug = slug[..40].TrimEnd('-');
        }

        return slug.Length == 0 ? null : slug;
    }

    private static string Extension(string contentType) => contentType switch
    {
        "image/png" => "png",
        _ => "jpg",
    };
}
