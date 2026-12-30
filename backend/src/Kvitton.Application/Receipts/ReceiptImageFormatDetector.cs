using System.Buffers.Binary;
using Kvitton.Application.Common;

namespace Kvitton.Application.Receipts;

public static class ReceiptImageFormatDetector
{
    private static ReadOnlySpan<byte> JpegHeader => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> JpegEndOfImage => [0xFF, 0xD9];

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> PngEndChunk =>
        [0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82];

    private static ReadOnlySpan<byte> IsoFileTypeBox => "ftyp"u8;

    private const int BoxHeaderLength = 8;

    private const int ExtendedBoxHeaderLength = 16;

    public static Result<ReceiptImageFormat> Detect(ReadOnlySpan<byte> content)
    {
        if (StartsWith(content, JpegHeader))
        {
            return EndsWith(content, JpegEndOfImage)
                ? ReceiptImageFormat.Jpeg
                : ReceiptErrors.FileCorrupt;
        }

        if (StartsWith(content, PngSignature))
        {
            return EndsWith(content, PngEndChunk)
                ? ReceiptImageFormat.Png
                : ReceiptErrors.FileCorrupt;
        }

        if (IsHeif(content))
        {
            return BoxesCoverTheFileExactly(content)
                ? ReceiptImageFormat.Heic
                : ReceiptErrors.FileCorrupt;
        }

        return ReceiptErrors.FileTypeNotSupported;
    }

    private static bool IsHeif(ReadOnlySpan<byte> content)
    {
        if (content.Length < 12 || !content.Slice(4, 4).SequenceEqual(IsoFileTypeBox))
        {
            return false;
        }

        var brand = content.Slice(8, 4);

        return brand.SequenceEqual("heic"u8)
            || brand.SequenceEqual("heix"u8)
            || brand.SequenceEqual("heim"u8)
            || brand.SequenceEqual("heis"u8)
            || brand.SequenceEqual("hevc"u8)
            || brand.SequenceEqual("hevx"u8)
            || brand.SequenceEqual("hevm"u8)
            || brand.SequenceEqual("hevs"u8)
            || brand.SequenceEqual("mif1"u8)
            || brand.SequenceEqual("msf1"u8);
    }

    private static bool BoxesCoverTheFileExactly(ReadOnlySpan<byte> content)
    {
        long offset = 0;

        while (offset < content.Length)
        {
            var remaining = content.Length - offset;

            if (remaining < BoxHeaderLength)
            {
                return false;
            }

            long size = BinaryPrimitives.ReadUInt32BigEndian(content.Slice((int)offset, 4));

            if (size == 0)
            {
                return true;
            }

            if (size == 1)
            {
                if (remaining < ExtendedBoxHeaderLength)
                {
                    return false;
                }

                var extended = BinaryPrimitives.ReadUInt64BigEndian(
                    content.Slice((int)offset + BoxHeaderLength, 8));

                if (extended is < ExtendedBoxHeaderLength or > (ulong)long.MaxValue)
                {
                    return false;
                }

                size = (long)extended;
            }
            else if (size < BoxHeaderLength)
            {
                return false;
            }

            offset += size;
        }

        return offset == content.Length;
    }

    private static bool StartsWith(ReadOnlySpan<byte> content, ReadOnlySpan<byte> prefix) =>
        content.Length >= prefix.Length && content[..prefix.Length].SequenceEqual(prefix);

    private static bool EndsWith(ReadOnlySpan<byte> content, ReadOnlySpan<byte> suffix) =>
        content.Length >= suffix.Length && content[^suffix.Length..].SequenceEqual(suffix);
}
