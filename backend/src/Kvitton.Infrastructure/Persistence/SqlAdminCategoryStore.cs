using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminCategoryStore : IAdminCategoryStore
{
    private readonly KvittonDbContext _context;

    public SqlAdminCategoryStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public Task<Category?> FindAsync(
        CategoryId categoryId,
        CancellationToken cancellationToken = default) =>
        _context.Categories
            .SingleOrDefaultAsync(category => category.Id == categoryId, cancellationToken);
}
