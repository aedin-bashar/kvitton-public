using Kvitton.Domain.Warranties;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class WarrantyTrackingIdConverter : ValueConverter<WarrantyTrackingId, Guid>
{
    public WarrantyTrackingIdConverter()
        : base(id => id.Value, value => new WarrantyTrackingId(value))
    {
    }
}
