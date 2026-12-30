using ImageMagick;
using Kvitton.Application.Common;
using Kvitton.Application.Receipts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Imaging;

public sealed class MagickReceiptImageProcessor : IReceiptImageProcessor
{
    private const uint ConvertedJpegQuality = 85;

    private const uint ThumbnailJpegQuality = 80;

    private readonly ReceiptUploadOptions _options;
    private readonly ILogger<MagickReceiptImageProcessor> _logger;

    public MagickReceiptImageProcessor(
        IOptions<ReceiptUploadOptions> options,
        ILogger<MagickReceiptImageProcessor> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _logger = logger;
    }

    public Result<ProcessedReceiptImage> Process(
        byte[] content,
        ReceiptImageFormat format,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var settings = new MagickReadSettings { Format = MagickFormatFor(format) };

        cancellationToken.ThrowIfCancellationRequested();

        if (content.Length == 0)
        {
            _logger.LogWarning("Rejected an empty upload declared as {Format}.", format);

            return ReceiptErrors.FileCorrupt;
        }

        try
        {
            var declared = Measure(content, settings);

            if (declared is null)
            {
                return ReceiptErrors.FileCorrupt;
            }

            var (declaredWidth, declaredHeight) = declared.Value;

            if ((ulong)declaredWidth * declaredHeight > (ulong)_options.MaxImagePixels)
            {
                _logger.LogWarning(
                    "Refused a {Width}x{Height} {Format} image: over the {Limit} pixel ceiling.",
                    declaredWidth,
                    declaredHeight,
                    format,
                    _options.MaxImagePixels);

                return ReceiptErrors.FileTooLarge;
            }

            cancellationToken.ThrowIfCancellationRequested();

            using var image = new MagickImage();
            image.Read(content, settings);

            image.AutoOrient();

            var stored = format is ReceiptImageFormat.Heic
                ? ConvertToJpeg(image)

                : content;

            cancellationToken.ThrowIfCancellationRequested();

            return new ProcessedReceiptImage(
                stored,
                ReceiptImageFormats.StoredContentType(format),

                (int)image.Width,
                (int)image.Height,
                Thumbnail(image, format));
        }
        catch (MagickException exception)
        {
            _logger.LogWarning(
                exception,
                "Could not read an upload declared as {Format}.",
                format);

            return ReceiptErrors.FileCorrupt;
        }
    }

    private (uint Width, uint Height)? Measure(byte[] content, MagickReadSettings settings)
    {
        using var header = new MagickImage();
        header.Ping(content, settings);

        if (header.Width == 0 || header.Height == 0)
        {
            _logger.LogWarning("Rejected an upload whose header declares no dimensions.");

            return null;
        }

        return (header.Width, header.Height);
    }

    private static byte[] ConvertToJpeg(MagickImage image)
    {
        image.Strip();
        image.Quality = ConvertedJpegQuality;

        return image.ToByteArray(MagickFormat.Jpeg);
    }

    private byte[]? Thumbnail(MagickImage image, ReceiptImageFormat format)
    {
        try
        {
            var edge = (uint)_options.ThumbnailLongestEdge;

            image.Resize(new MagickGeometry(edge, edge) { Greater = true });

            image.Strip();
            image.Quality = ThumbnailJpegQuality;

            return image.ToByteArray(MagickFormat.Jpeg);
        }
        catch (MagickException exception)
        {
            _logger.LogWarning(
                exception,
                "Stored a {Format} receipt image without a thumbnail: it could not be resized.",
                format);

            return null;
        }
    }

    private static MagickFormat MagickFormatFor(ReceiptImageFormat format) => format switch
    {
        ReceiptImageFormat.Jpeg => MagickFormat.Jpeg,
        ReceiptImageFormat.Png => MagickFormat.Png,
        ReceiptImageFormat.Heic => MagickFormat.Heic,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a receipt image format."),
    };
}
