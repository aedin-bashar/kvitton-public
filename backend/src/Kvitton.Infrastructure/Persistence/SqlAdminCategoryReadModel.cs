using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminCategoryReadModel : IAdminCategoryReadModel
{
    private readonly KvittonDbContext _context;

    public SqlAdminCategoryReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<Category>> ListSystemAsync(
        CancellationToken cancellationToken = default) =>
        await _context.Categories
            .AsNoTracking()
            .Where(category => category.IsSystem)
            .OrderBy(category => category.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
