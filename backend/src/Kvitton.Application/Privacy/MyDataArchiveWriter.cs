using System.IO.Compression;

namespace Kvitton.Application.Privacy;

internal sealed record MyDataArchiveImage(string EntryPath, byte[] Content);

internal static class MyDataArchiveWriter
{
    internal const string ImageFolder = "bilder";

    public static byte[] Write(byte[] dataJson, IReadOnlyList<MyDataArchiveImage> images)
    {
        ArgumentNullException.ThrowIfNull(dataJson);
        ArgumentNullException.ThrowIfNull(images);

        using var buffer = new MemoryStream();

        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var data = archive.CreateEntry(MyDataJsonWriter.EntryName, CompressionLevel.Optimal);
            using (var entryStream = data.Open())
            {
                entryStream.Write(dataJson, 0, dataJson.Length);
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
