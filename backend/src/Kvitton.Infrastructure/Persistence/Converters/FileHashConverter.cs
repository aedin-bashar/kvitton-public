using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class FileHashConverter : ValueConverter<FileHash, byte[]>
{
    public FileHashConverter()
        : base(hash => hash.ToArray(), bytes => FileHash.FromBytes(bytes))
    {
    }
}
