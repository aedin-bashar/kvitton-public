using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminCategoriesHandler
    : IRequestHandler<ListAdminCategories, Result<IReadOnlyList<AdminCategorySummary>>>
{
    private readonly IAdminCategoryReadModel _categories;

    public ListAdminCategoriesHandler(IAdminCategoryReadModel categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        _categories = categories;
    }

    public async Task<Result<IReadOnlyList<AdminCategorySummary>>> HandleAsync(
        ListAdminCategories request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var categories = await _categories
            .ListSystemAsync(cancellationToken)
            .ConfigureAwait(false);

        return categories.Select(AdminCategorySummary.From).ToArray();
    }
}
