using System.IO.Compression;
using System.Text;

namespace Kvitton.Application.Export;

internal sealed record ReceiptArchiveImage(string EntryPath, byte[] Content);

internal static class ReceiptArchiveWriter
{
    internal const string ManifestEntryName = "manifest.csv";

    internal const string ImageFolder = "bilder";

    public static byte[] Write(string manifestCsv, IReadOnlyList<ReceiptArchiveImage> images)
    {
        ArgumentNullException.ThrowIfNull(manifestCsv);
        ArgumentNullException.ThrowIfNull(images);

        using var buffer = new MemoryStream();

        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifest = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
            using (var entryStream = manifest.Open())
            {
                var preamble = Encoding.UTF8.GetPreamble();
                entryStream.Write(preamble, 0, preamble.Length);

                var body = Encoding.UTF8.GetBytes(manifestCsv);
                entryStream.Write(body, 0, body.Length);
            }

            foreach (var image in images)
            {
                var entry = archive.CreateEntry(image.EntryPath, CompressionLevel.NoCompression);
                using var entryStream = entry.Open();
                entryStream.Write(image.Content, 0, image.Content.Length);
            }
        }

        return buffer.ToArray();
    }
}
