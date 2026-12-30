using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

public interface ICategoryRuleLearner
{
    public Task LearnAsync(
        Guid userId,
        CategoryId categoryId,
        string normalisedMerchantKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
