using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class CategoryRuleIdConverter : ValueConverter<CategoryRuleId, Guid>
{
    public CategoryRuleIdConverter()
        : base(id => id.Value, value => new CategoryRuleId(value))
    {
    }
}
