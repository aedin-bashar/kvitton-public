using System.Text;
using ImageMagick;

namespace Kvitton.Api.Tests.Endpoints;

internal static class UploadPayloads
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

    internal static byte[] Of(string key) => key switch
    {
        "photograph" => Photograph(PhotographNames[0]),
        "photograph-2" => Photograph(PhotographNames[1]),
        "photograph-3" => Photograph(PhotographNames[2]),
        "photograph-4" => Photograph(PhotographNames[3]),
        "photograph-5" => Photograph(PhotographNames[4]),
        "photograph-6" => Photograph(PhotographNames[5]),
        "heic" => Heic(),
        "png" => Draw(400, 600, MagickFormat.Png),

        "truncated-photograph" => Half(Photograph(PhotographNames[0])),
        "truncated-heic" => Half(Heic()),
        "truncated-png" => Half(Draw(400, 600, MagickFormat.Png)),

        "photograph-with-a-tail" => [.. Photograph(PhotographNames[0]), .. new byte[64]],

        "a-png-wearing-a-jpegs-markers" =>
            [0xFF, 0xD8, 0xFF, .. Draw(64, 64, MagickFormat.Png), 0xFF, 0xD9],

        "pdf" => "%PDF-1.7\n%âãÏÓ\n"u8.ToArray(),
        "postscript" => "%!PS-Adobe-3.0 EPSF-3.0\n%%BoundingBox: 0 0 10 10\nshowpage\n"u8.ToArray(),
        "gif" => [.. "GIF89a"u8, .. new byte[64]],
        "bmp" => [.. "BM"u8, .. new byte[64]],
        "webp" => [.. "RIFF"u8, 0x40, 0x00, 0x00, 0x00, .. "WEBP"u8, .. new byte[64]],
        "svg" => "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"9\" height=\"9\"/></svg>"u8.ToArray(),
        "zip" => [0x50, 0x4B, 0x03, 0x04, .. new byte[64]],
        "windows-executable" => [.. "MZ"u8, .. new byte[64]],

        "avif" => Ftyp("avif"),
        "mp4" => Ftyp("mp42"),

        "nothing-at-all" => [],

        "over-the-request-limit" => OversizedJpeg(),

        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No such upload payload."),
    };

    internal const int DefaultMaxUploadBytes = 10 * 1024 * 1024;

    internal const int DefaultMaxStoredBytes = 4 * 1024 * 1024;

    internal static byte[] Photograph(string name) => Fixture(name);

    internal static byte[] Heic() => Fixture(HeicName);

    internal static byte[] Draw(uint width, uint height, MagickFormat format)
    {
        using var image = new MagickImage(MagickColors.White, width, height);

        image.AddNoise(NoiseType.Uniform);

        return image.ToByteArray(format);
    }

    private static byte[] Fixture(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static byte[] Half(byte[] whole) => whole[..(whole.Length / 2)];

    private static byte[] Ftyp(string brand) =>
    [
        0x00, 0x00, 0x00, 0x0C, .. "ftyp"u8, .. Encoding.ASCII.GetBytes(brand),
        0x00, 0x00, 0x00, 0x48, .. "mdat"u8, .. new byte[64],
    ];

    private static byte[] OversizedJpeg()
    {
        var bytes = new byte[DefaultMaxUploadBytes + 1];

        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[^2] = 0xFF;
        bytes[^1] = 0xD9;

        return bytes;
    }
}
