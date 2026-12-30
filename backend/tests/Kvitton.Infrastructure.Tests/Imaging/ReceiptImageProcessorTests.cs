using ImageMagick;
using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Imaging;

public class ReceiptImageProcessorTests
{
    private static MagickReceiptImageProcessor Processor(
        int thumbnailLongestEdge = 400,
        int maxImagePixels = 60_000_000) =>
        new(
            Options.Create(new ReceiptUploadOptions
            {
                ThumbnailLongestEdge = thumbnailLongestEdge,
                MaxImagePixels = maxImagePixels,
            }),
            NullLogger<MagickReceiptImageProcessor>.Instance);

    private static (uint Width, uint Height) SizeOf(byte[] image)
    {
        using var read = new MagickImage(image);

        return (read.Width, read.Height);
    }

    [Fact]
    public void A_jpeg_is_stored_as_the_very_bytes_that_were_uploaded()
    {
        var uploaded = TestImages.Jpeg(600, 800);

        var result = Processor().Process(uploaded, ReceiptImageFormat.Jpeg);

        Assert.True(result.IsSuccess);
        Assert.Same(uploaded, result.Value.Content);
        Assert.Equal("image/jpeg", result.Value.ContentType);
    }

    [Fact]
    public void A_png_is_stored_as_the_very_bytes_that_were_uploaded()
    {
        var uploaded = TestImages.Png(320, 240);

        var result = Processor().Process(uploaded, ReceiptImageFormat.Png);

        Assert.True(result.IsSuccess);
        Assert.Same(uploaded, result.Value.Content);
        Assert.Equal("image/png", result.Value.ContentType);
    }

    [Fact]
    public void The_dimensions_are_the_picture_s()
    {
        var result = Processor().Process(TestImages.Jpeg(640, 480), ReceiptImageFormat.Jpeg);

        Assert.Equal(640, result.Value.Width);
        Assert.Equal(480, result.Value.Height);
    }

    [Fact]
    public void The_dimensions_are_the_ones_the_picture_displays_at()
    {
        var result = Processor().Process(TestImages.RotatedJpeg(800, 600), ReceiptImageFormat.Jpeg);

        Assert.True(result.IsSuccess);
        Assert.Equal(600, result.Value.Width);
        Assert.Equal(800, result.Value.Height);
    }

    [Fact]
    public void A_heic_is_converted_to_a_jpeg()
    {
        var uploaded = TestImages.Heic();

        var result = Processor().Process(uploaded, ReceiptImageFormat.Heic);

        Assert.True(result.IsSuccess);
        Assert.Equal("image/jpeg", result.Value.ContentType);

        Assert.NotSame(uploaded, result.Value.Content);
        Assert.Equal([0xFF, 0xD8, 0xFF], result.Value.Content[..3]);
    }

    [Fact]
    public void The_converted_jpeg_holds_the_picture_that_was_in_the_heic()
    {
        var result = Processor().Process(TestImages.Heic(), ReceiptImageFormat.Heic);

        var (width, height) = TestImages.HeicSize;

        Assert.Equal((int)width, result.Value.Width);
        Assert.Equal((int)height, result.Value.Height);
        Assert.Equal((width, height), SizeOf(result.Value.Content));
    }

    [Fact]
    public void The_converted_jpeg_carries_no_metadata()
    {
        var result = Processor().Process(TestImages.Heic(), ReceiptImageFormat.Heic);

        using var converted = new MagickImage(result.Value.Content);

        Assert.Null(converted.GetExifProfile());
    }

    [Fact]
    public void The_thumbnail_of_a_heic_is_a_jpeg_bounded_by_its_longest_edge()
    {
        var result = Processor(thumbnailLongestEdge: 400).Process(
            TestImages.Heic(),
            ReceiptImageFormat.Heic);

        var thumbnail = result.Value.Thumbnail;

        Assert.NotNull(thumbnail);
        Assert.Equal([0xFF, 0xD8, 0xFF], thumbnail[..3]);

        var (width, height) = SizeOf(thumbnail);

        Assert.Equal(400u, height);
        Assert.Equal(133u, width);
    }

    [Theory]
    [InlineData("sample-01.jpg", 1334u, 4025u)]
    [InlineData("sample-02.jpg", 1259u, 3302u)]
    [InlineData("sample-03.jpg", 1323u, 3652u)]
    [InlineData("sample-04.jpg", 1139u, 4124u)]
    [InlineData("sample-05.jpg", 1216u, 3828u)]
    [InlineData("sample-06.jpg", 999u, 3508u)]
    public void A_synthetic_camera_fixture_is_stored_as_it_arrived(string name, uint width, uint height)
    {
        var uploaded = TestImages.Photograph(name);

        var result = Processor().Process(uploaded, ReceiptImageFormat.Jpeg);

        Assert.True(result.IsSuccess);
        Assert.Same(uploaded, result.Value.Content);
        Assert.Equal((int)width, result.Value.Width);
        Assert.Equal((int)height, result.Value.Height);
    }

    [Theory]
    [InlineData("sample-01.jpg")]
    [InlineData("sample-04.jpg")]
    public void The_thumbnail_of_a_photograph_keeps_none_of_its_exif(string name)
    {
        var uploaded = TestImages.Photograph(name);

        using var original = new MagickImage(uploaded);
        Assert.NotNull(original.GetExifProfile());

        var result = Processor(thumbnailLongestEdge: 400).Process(uploaded, ReceiptImageFormat.Jpeg);

        using var thumbnail = new MagickImage(result.Value.Thumbnail!);

        Assert.Null(thumbnail.GetExifProfile());
        Assert.Equal(400u, thumbnail.Height);
    }

    [Fact]
    public void The_thumbnail_is_a_jpeg_bounded_by_its_longest_edge()
    {
        var result = Processor(thumbnailLongestEdge: 400).Process(
            TestImages.Jpeg(1200, 1600),
            ReceiptImageFormat.Jpeg);

        var thumbnail = result.Value.Thumbnail;

        Assert.NotNull(thumbnail);

        Assert.Equal([0xFF, 0xD8, 0xFF], thumbnail[..3]);

        Assert.Equal((300u, 400u), SizeOf(thumbnail));
    }

    [Fact]
    public void The_thumbnail_of_a_landscape_picture_is_bounded_the_same_way()
    {
        var result = Processor(thumbnailLongestEdge: 400).Process(
            TestImages.Png(1600, 1200),
            ReceiptImageFormat.Png);

        Assert.Equal((400u, 300u), SizeOf(result.Value.Thumbnail!));
    }

    [Fact]
    public void A_picture_smaller_than_the_thumbnail_is_not_enlarged()
    {
        var result = Processor(thumbnailLongestEdge: 400).Process(
            TestImages.Jpeg(120, 90),
            ReceiptImageFormat.Jpeg);

        Assert.Equal((120u, 90u), SizeOf(result.Value.Thumbnail!));
    }

    [Fact]
    public void The_thumbnail_is_turned_the_right_way_up()
    {
        var result = Processor(thumbnailLongestEdge: 400).Process(
            TestImages.RotatedJpeg(800, 600),
            ReceiptImageFormat.Jpeg);

        Assert.Equal((300u, 400u), SizeOf(result.Value.Thumbnail!));
    }

    [Fact]
    public void The_thumbnail_carries_none_of_the_original_s_metadata()
    {
        var uploaded = TestImages.JpegWithLocation(1000, 800);

        using var original = new MagickImage(uploaded);
        Assert.NotNull(original.GetExifProfile());

        var result = Processor().Process(uploaded, ReceiptImageFormat.Jpeg);

        using var thumbnail = new MagickImage(result.Value.Thumbnail!);
        Assert.Null(thumbnail.GetExifProfile());
    }

    [Fact]
    public void Jpeg_bytes_offered_as_heic_are_refused()
    {
        var result = Processor().Process(TestImages.Jpeg(200, 200), ReceiptImageFormat.Heic);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void Png_bytes_offered_as_jpeg_are_refused()
    {
        var result = Processor().Process(TestImages.Png(200, 200), ReceiptImageFormat.Jpeg);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Theory]
    [InlineData(ReceiptImageFormat.Jpeg)]
    [InlineData(ReceiptImageFormat.Png)]
    [InlineData(ReceiptImageFormat.Heic)]
    public void A_postscript_payload_is_refused_whatever_it_claims_to_be(ReceiptImageFormat format)
    {
        var result = Processor().Process(TestImages.PostScript(), format);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void A_truncated_jpeg_decodes_as_far_as_it_got_and_the_detector_is_what_refuses_it()
    {
        var uploaded = TestImages.Jpeg(800, 600);

        var result = Processor().Process(uploaded[..(uploaded.Length / 2)], ReceiptImageFormat.Jpeg);

        Assert.True(result.IsSuccess);
        Assert.Equal(800, result.Value.Width);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void Bytes_that_are_not_an_image_are_refused(int length)
    {
        var result = Processor().Process(new byte[length], ReceiptImageFormat.Jpeg);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
    }

    [Fact]
    public void A_picture_over_the_pixel_ceiling_is_refused()
    {
        var result = Processor(maxImagePixels: 1_000_000).Process(
            TestImages.Png(1200, 1000),
            ReceiptImageFormat.Png);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.FileTooLarge, result.Error);
    }

    [Fact]
    public void A_picture_under_the_pixel_ceiling_is_accepted()
    {
        var result = Processor(maxImagePixels: 1_000_000).Process(
            TestImages.Png(900, 900),
            ReceiptImageFormat.Png);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Nothing_is_processed_without_bytes()
    {
        Assert.Throws<ArgumentNullException>(
            () => Processor().Process(null!, ReceiptImageFormat.Jpeg));
    }

    [Fact]
    public void An_unknown_format_is_a_programming_error_rather_than_a_refusal()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Processor().Process(TestImages.Jpeg(64, 64), (ReceiptImageFormat)42));
    }

    [Fact]
    public void Cancellation_is_observed()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => Processor().Process(TestImages.Jpeg(64, 64), ReceiptImageFormat.Jpeg, cancelled.Token));
    }
}
