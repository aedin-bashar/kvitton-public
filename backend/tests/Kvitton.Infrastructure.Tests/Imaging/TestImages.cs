using ImageMagick;

namespace Kvitton.Infrastructure.Tests.Imaging;

internal static class TestImages
{
    internal static IReadOnlyList<string> PhotographNames { get; } =
    [
        "sample-01.jpg",
        "sample-02.jpg",
        "sample-03.jpg",
        "sample-04.jpg",
        "sample-05.jpg",
        "sample-06.jpg",
    ];

    internal const string HeicName = "sample-01.heic";

    internal static byte[] Photograph(string name) => Fixture(name);

    internal static byte[] Heic() => Fixture(HeicName);

    internal static (uint Width, uint Height) HeicSize => (300, 905);

    private static byte[] Fixture(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Imaging", "Fixtures", name));

    internal static byte[] Jpeg(uint width, uint height) => Draw(width, height, MagickFormat.Jpeg);

    internal static byte[] Png(uint width, uint height) => Draw(width, height, MagickFormat.Png);

    internal static byte[] RotatedJpeg(uint width, uint height)
    {
        using var image = Canvas(width, height);

        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)6);

        image.SetProfile(exif);
        image.Orientation = OrientationType.RightTop;

        return image.ToByteArray(MagickFormat.Jpeg);
    }

    internal static byte[] JpegWithLocation(uint width, uint height)
    {
        using var image = Canvas(width, height);

        var exif = new ExifProfile();

        exif.SetValue(ExifTag.GPSLatitudeRef, "N");
        exif.SetValue(ExifTag.GPSLatitude, [new Rational(59), new Rational(20), new Rational(0)]);
        exif.SetValue(ExifTag.GPSLongitudeRef, "E");
        exif.SetValue(ExifTag.GPSLongitude, [new Rational(18), new Rational(4), new Rational(0)]);
        image.SetProfile(exif);

        return image.ToByteArray(MagickFormat.Jpeg);
    }

    internal static byte[] PostScript() =>
        "%!PS-Adobe-3.0 EPSF-3.0\n%%BoundingBox: 0 0 10 10\nshowpage\n"u8.ToArray();

    private static byte[] Draw(uint width, uint height, MagickFormat format)
    {
        using var image = Canvas(width, height);

        return image.ToByteArray(format);
    }

    private static MagickImage Canvas(uint width, uint height)
    {
        var image = new MagickImage(MagickColors.White, width, height);

        image.AddNoise(NoiseType.Uniform);

        return image;
    }
}
