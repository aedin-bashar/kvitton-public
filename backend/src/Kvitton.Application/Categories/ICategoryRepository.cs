using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

public interface ICategoryRepository
{
    public Task<Category?> FindAsync(CategoryId id, CancellationToken cancellationToken = default);

    public Task<Category?> FindOwnedAsync(
        CategoryId id,
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Category>> ListForAsync(
        Guid userId,
        bool includeRetired = false,
        CancellationToken cancellationToken = default);

    public void Add(Category category);
}
