using System.Reflection;
using System.Text;
using Kvitton.Application.Receipts;

namespace Kvitton.Application.Tests.Receipts;

public class ReceiptImageFormatDetectorTests
{
    private static byte[] Jpeg(int payloadLength = 64) =>
        [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[payloadLength], 0xFF, 0xD9];

    private static byte[] Png(int payloadLength = 64) =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        .. new byte[payloadLength],
        0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    private static byte[] Heic(string brand = "heic", int mediaLength = 64, int? actualMediaLength = null)
    {
        var declared = BoxHeader(BoxHeaderLength + mediaLength, "mdat");

        return
        [
            .. BoxHeader(BoxHeaderLength + 4, "ftyp"),
            .. Encoding.ASCII.GetBytes(brand),
            .. declared,
            .. new byte[actualMediaLength ?? mediaLength],
        ];
    }

    private const int BoxHeaderLength = 8;

    private static byte[] BoxHeader(int size, string type) =>
    [
        (byte)(size >> 24), (byte)(size >> 16), (byte)(size >> 8), (byte)size,
        .. Encoding.ASCII.GetBytes(type),
    ];

    [Fact]
    public void A_whole_jpeg_is_a_jpeg()
    {
        var result = ReceiptImageFormatDetector.Detect(Jpeg());

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Jpeg, result.Value);
    }

    [Fact]
    public void A_whole_png_is_a_png()
    {
        var result = ReceiptImageFormatDetector.Detect(Png());

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Png, result.Value);
    }

    [Theory]
    [InlineData("heic")]
    [InlineData("heix")]
    [InlineData("heim")]
    [InlineData("heis")]
    [InlineData("hevc")]
    [InlineData("hevx")]
    [InlineData("hevm")]
    [InlineData("hevs")]
    [InlineData("mif1")]
    [InlineData("msf1")]
    public void Every_heif_image_brand_is_a_heic(string brand)
    {
        var result = ReceiptImageFormatDetector.Detect(Heic(brand));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Heic, result.Value);
    }

    [Fact]
    public void A_heic_whose_last_box_runs_to_the_end_of_the_file_is_whole()
    {
        byte[] file =
        [
            .. BoxHeader(BoxHeaderLength + 4, "ftyp"),
            .. "heic"u8.ToArray(),
            0x00, 0x00, 0x00, 0x00, .. "mdat"u8.ToArray(),
            .. new byte[64],
        ];

        Assert.Equal(ReceiptImageFormat.Heic, ReceiptImageFormatDetector.Detect(file).Value);
    }

    [Fact]
    public void A_pdf_is_not_a_receipt_image()
    {
        var result = ReceiptImageFormatDetector.Detect("%PDF-1.7\n"u8);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public void A_postscript_payload_is_not_a_receipt_image()
    {
        var result = ReceiptImageFormatDetector.Detect("%!PS-Adobe-3.0 EPSF-3.0\n"u8);

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public void A_gif_is_not_a_receipt_image()
    {
        var result = ReceiptImageFormatDetector.Detect("GIF89a"u8);

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public void An_avif_is_not_a_receipt_image()
    {
        var result = ReceiptImageFormatDetector.Detect(Heic("avif"));

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public void An_mp4_is_not_a_receipt_image()
    {
        var result = ReceiptImageFormatDetector.Detect(Heic("mp42"));

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(11)]
    public void Too_few_bytes_to_tell_is_not_a_receipt_image(int length)
    {
        var result = ReceiptImageFormatDetector.Detect(new byte[length]);

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public void No_bytes_at_all_is_a_refusal_and_not_an_exception()
    {
        var result = ReceiptImageFormatDetector.Detect(null!);

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public void A_truncated_jpeg_is_corrupt()
    {
        var whole = Jpeg(payloadLength: 400);

        var result = ReceiptImageFormatDetector.Detect(whole[..(whole.Length / 2)]);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void A_jpeg_whose_end_marker_is_only_in_its_preview_thumbnail_is_corrupt()
    {
        byte[] truncatedAfterThePreview =
        [
            0xFF, 0xD8, 0xFF, 0xE1, .. new byte[32], 0xFF, 0xD9, .. new byte[32],
        ];

        Assert.Equal(
            ReceiptErrors.FileCorrupt,
            ReceiptImageFormatDetector.Detect(truncatedAfterThePreview).Error);
    }

    [Fact]
    public void A_truncated_png_is_corrupt()
    {
        var whole = Png(payloadLength: 400);

        var result = ReceiptImageFormatDetector.Detect(whole[..(whole.Length / 2)]);

        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void A_png_missing_only_its_iend_crc_is_corrupt()
    {
        var whole = Png();

        Assert.Equal(
            ReceiptErrors.FileCorrupt,
            ReceiptImageFormatDetector.Detect(whole[..^1]).Error);
    }

    [Fact]
    public void A_truncated_heic_is_corrupt()
    {
        var result = ReceiptImageFormatDetector.Detect(
            Heic(mediaLength: 400, actualMediaLength: 100));

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void A_heic_whose_boxes_overrun_the_file_is_corrupt()
    {
        byte[] file = [.. BoxHeader(4096, "ftyp"), .. "heic"u8.ToArray(), .. new byte[64]];

        Assert.Equal(ReceiptErrors.FileCorrupt, ReceiptImageFormatDetector.Detect(file).Error);
    }

    [Fact]
    public void A_heic_box_smaller_than_its_own_header_is_corrupt()
    {
        byte[] file =
        [
            .. BoxHeader(BoxHeaderLength + 4, "ftyp"),
            .. "heic"u8.ToArray(),
            0x00, 0x00, 0x00, 0x04,
            .. BoxHeader(BoxHeaderLength + 8, "mdat"),
            .. new byte[8],
        ];

        Assert.Equal(ReceiptErrors.FileCorrupt, ReceiptImageFormatDetector.Detect(file).Error);
    }

    [Fact]
    public void A_heic_64_bit_box_smaller_than_its_own_header_is_corrupt()
    {
        byte[] file =
        [
            .. BoxHeader(BoxHeaderLength + 4, "ftyp"),
            .. "heic"u8.ToArray(),
            0x00, 0x00, 0x00, 0x01, .. "mdat"u8.ToArray(),
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            .. new byte[64],
        ];

        Assert.Equal(ReceiptErrors.FileCorrupt, ReceiptImageFormatDetector.Detect(file).Error);
    }

    [Fact]
    public void A_heic_using_the_64_bit_size_form_is_read_correctly()
    {
        byte[] file =
        [
            .. BoxHeader(BoxHeaderLength + 4, "ftyp"),
            .. "heic"u8.ToArray(),
            0x00, 0x00, 0x00, 0x01, .. "mdat"u8.ToArray(),
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x50,
            .. new byte[64],
        ];

        Assert.Equal(ReceiptImageFormat.Heic, ReceiptImageFormatDetector.Detect(file).Value);
    }

    [Fact]
    public void There_is_no_way_to_tell_the_detector_what_the_upload_claimed_to_be()
    {
        var overloads = typeof(ReceiptImageFormatDetector)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name == nameof(ReceiptImageFormatDetector.Detect))
            .ToList();

        var only = Assert.Single(overloads);
        var parameter = Assert.Single(only.GetParameters());

        Assert.Equal(typeof(ReadOnlySpan<byte>), parameter.ParameterType);
    }
}
