using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public interface IAdminCategoryReadModel
{
    public Task<IReadOnlyList<Category>> ListSystemAsync(CancellationToken cancellationToken = default);
}
