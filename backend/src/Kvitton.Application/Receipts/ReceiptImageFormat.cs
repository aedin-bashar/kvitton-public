namespace Kvitton.Application.Receipts;

public enum ReceiptImageFormat
{
    Jpeg,

    Png,

    Heic,
}

public static class ReceiptImageFormats
{
    public const string JpegContentType = "image/jpeg";

    public const string PngContentType = "image/png";

    public static string StoredContentType(ReceiptImageFormat format) => format switch
    {
        ReceiptImageFormat.Jpeg or ReceiptImageFormat.Heic => JpegContentType,
        ReceiptImageFormat.Png => PngContentType,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a receipt image format."),
    };
}
