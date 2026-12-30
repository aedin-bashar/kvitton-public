using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class FileHashComparer : ValueComparer<FileHash>
{
    public FileHashComparer()
        : base((left, right) => left == right, hash => hash.GetHashCode(), hash => hash)
    {
    }
}
