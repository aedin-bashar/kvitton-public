using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlCategoryRepository : ICategoryRepository
{
    private readonly KvittonDbContext _context;

    public SqlCategoryRepository(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<Category?> FindAsync(
        CategoryId id,
        CancellationToken cancellationToken = default) =>
        await _context.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(category => category.Id == id, cancellationToken)
            .ConfigureAwait(false);

    public async Task<Category?> FindOwnedAsync(
        CategoryId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.Categories

            .Where(category =>
                category.Id == id
                && !category.IsSystem
                && category.UserId == userId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Category>> ListForAsync(
        Guid userId,
        bool includeRetired = false,
        CancellationToken cancellationToken = default) =>
        await _context.Categories
            .AsNoTracking()

            .Where(category => includeRetired || category.IsActive)

            .Where(category => category.IsSystem || category.UserId == userId)
            .OrderBy(category => category.SortOrder)
            .ThenBy(category => category.NameSv)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(Category category) => _context.Categories.Add(category);
}
