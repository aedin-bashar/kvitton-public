using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class ReceiptIdConverter : ValueConverter<ReceiptId, Guid>
{
    public ReceiptIdConverter()
        : base(id => id.Value, value => new ReceiptId(value))
    {
    }
}
