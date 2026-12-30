using Kvitton.Domain.Merchants;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class MerchantIdConverter : ValueConverter<MerchantId, Guid>
{
    public MerchantIdConverter()
        : base(id => id.Value, value => new MerchantId(value))
    {
    }
}
