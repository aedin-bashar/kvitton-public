using Kvitton.Domain.Budgets;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kvitton.Infrastructure.Persistence.Converters;

public sealed class BudgetIdConverter : ValueConverter<BudgetId, Guid>
{
    public BudgetIdConverter()
        : base(id => id.Value, value => new BudgetId(value))
    {
    }
}
