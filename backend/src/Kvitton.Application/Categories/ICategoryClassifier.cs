using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Categories;

public interface ICategoryClassifier
{
    public Task ClassifyAsync(
        Receipt receipt,
        Merchant? merchant,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
