using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Categories;

internal sealed class ListCategoriesHandler
    : IRequestHandler<ListCategories, Result<IReadOnlyList<CategorySummary>>>
{
    private readonly ICategoryRepository _categories;

    public ListCategoriesHandler(ICategoryRepository categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        _categories = categories;
    }

    public async Task<Result<IReadOnlyList<CategorySummary>>> HandleAsync(
        ListCategories request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var categories = await _categories
            .ListForAsync(request.UserId, request.IncludeRetired, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<CategorySummary> summaries =
        [
            .. categories.Select(CategorySummary.From),
        ];

        return Result<IReadOnlyList<CategorySummary>>.Success(summaries);
    }
}
