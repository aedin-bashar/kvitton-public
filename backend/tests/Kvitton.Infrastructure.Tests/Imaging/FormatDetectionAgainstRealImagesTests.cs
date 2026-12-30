using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Imaging;

public class FormatDetectionAgainstRealImagesTests
{
    [Fact]
    public void A_real_jpeg_is_recognised_and_is_whole()
    {
        var result = ReceiptImageFormatDetector.Detect(TestImages.Jpeg(640, 480));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Jpeg, result.Value);
    }

    [Fact]
    public void A_real_jpeg_carrying_exif_is_still_recognised_and_still_whole()
    {
        var result = ReceiptImageFormatDetector.Detect(TestImages.JpegWithLocation(320, 240));

        Assert.Equal(ReceiptImageFormat.Jpeg, result.Value);
    }

    [Fact]
    public void A_real_png_is_recognised_and_is_whole()
    {
        var result = ReceiptImageFormatDetector.Detect(TestImages.Png(320, 240));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Png, result.Value);
    }

    [Fact]
    public void A_real_postscript_payload_is_refused_before_any_decoder_sees_it()
    {
        var result = ReceiptImageFormatDetector.Detect(TestImages.PostScript());

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(90)]
    public void A_real_jpeg_cut_short_anywhere_is_corrupt(int percentageKept)
    {
        var whole = TestImages.Jpeg(800, 600);

        var result = ReceiptImageFormatDetector.Detect(whole[..(whole.Length * percentageKept / 100)]);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(90)]
    public void A_real_png_cut_short_anywhere_is_corrupt(int percentageKept)
    {
        var whole = TestImages.Png(800, 600);

        var result = ReceiptImageFormatDetector.Detect(whole[..(whole.Length * percentageKept / 100)]);

        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Theory]
    [InlineData("sample-01.jpg")]
    [InlineData("sample-02.jpg")]
    [InlineData("sample-03.jpg")]
    [InlineData("sample-04.jpg")]
    [InlineData("sample-05.jpg")]
    [InlineData("sample-06.jpg")]
    public void A_synthetic_camera_fixture_is_recognised_and_is_whole(string name)
    {
        var result = ReceiptImageFormatDetector.Detect(TestImages.Photograph(name));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Jpeg, result.Value);
    }

    [Fact]
    public void Every_committed_photograph_ends_exactly_at_its_end_marker()
    {
        foreach (var name in TestImages.PhotographNames)
        {
            var photograph = TestImages.Photograph(name);

            Assert.Equal([0xFF, 0xD9], photograph[^2..]);
        }
    }

    [Fact]
    public void A_photograph_with_anything_appended_is_corrupt()
    {
        byte[] withATail = [.. TestImages.Photograph(TestImages.PhotographNames[0]), 0x00];

        Assert.Equal(ReceiptErrors.FileCorrupt, ReceiptImageFormatDetector.Detect(withATail).Error);
    }

    [Fact]
    public void A_real_heic_is_recognised_and_is_whole()
    {
        var result = ReceiptImageFormatDetector.Detect(TestImages.Heic());

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptImageFormat.Heic, result.Value);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(90)]
    public void A_real_heic_cut_short_is_corrupt(int percentageKept)
    {
        var whole = TestImages.Heic();

        var result = ReceiptImageFormatDetector.Detect(whole[..(whole.Length * percentageKept / 100)]);

        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void A_heic_found_to_be_a_heic_is_decoded_as_one_and_comes_back_a_jpeg()
    {
        var uploaded = TestImages.Heic();

        var format = ReceiptImageFormatDetector.Detect(uploaded);

        Assert.Equal(ReceiptImageFormat.Heic, format.Value);

        var processor = new MagickReceiptImageProcessor(
            Options.Create(new ReceiptUploadOptions()),
            NullLogger<MagickReceiptImageProcessor>.Instance);

        var processed = processor.Process(uploaded, format.Value);

        Assert.True(processed.IsSuccess);
        Assert.Equal("image/jpeg", processed.Value.ContentType);
    }

    [Fact]
    public void What_the_bytes_are_found_to_be_is_what_the_decoder_is_told()
    {
        var uploaded = TestImages.Png(500, 400);

        var format = ReceiptImageFormatDetector.Detect(uploaded);

        Assert.True(format.IsSuccess);

        var processor = new MagickReceiptImageProcessor(
            Options.Create(new ReceiptUploadOptions()),
            NullLogger<MagickReceiptImageProcessor>.Instance);

        var processed = processor.Process(uploaded, format.Value);

        Assert.True(processed.IsSuccess);
        Assert.Equal("image/png", processed.Value.ContentType);
        Assert.Equal(500, processed.Value.Width);
    }
}
