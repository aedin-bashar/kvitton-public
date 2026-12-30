using System.ComponentModel.DataAnnotations;
using Kvitton.Application.Receipts;

namespace Kvitton.Infrastructure.Imaging;

public sealed class ReceiptUploadOptions : IReceiptUploadLimits
{
    public const string SectionName = "ReceiptUpload";

    [Range(65_536, 104_857_600)]
    public int MaxUploadBytes { get; set; } = 10 * 1024 * 1024;

    [Range(65_536, 104_857_600)]
    public int MaxStoredBytes { get; set; } = 4 * 1024 * 1024;

    [Range(64, 2000)]
    public int ThumbnailLongestEdge { get; set; } = 400;

    [Range(1_000_000, 500_000_000)]
    public int MaxImagePixels { get; set; } = 60_000_000;
}
