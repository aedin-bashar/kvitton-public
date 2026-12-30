using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public interface IAdminCategoryStore
{
    public Task<Category?> FindAsync(
        CategoryId categoryId,
        CancellationToken cancellationToken = default);
}
