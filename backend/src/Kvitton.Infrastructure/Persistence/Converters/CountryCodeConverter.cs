using Kvitton.Domain.Merchants;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class CountryCodeConverter : ValueConverter<CountryCode, string>
{
    public CountryCodeConverter()
        : base(code => code.Value, value => CountryCode.From(value))
    {
    }
}
