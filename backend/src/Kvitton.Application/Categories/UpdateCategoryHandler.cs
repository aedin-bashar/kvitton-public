using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Categories;

internal sealed class UpdateCategoryHandler : IRequestHandler<UpdateCategory, Result<CategorySummary>>
{
    private readonly ICategoryRepository _categories;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateCategoryHandler(ICategoryRepository categories, IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _categories = categories;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<CategorySummary>> HandleAsync(
        UpdateCategory request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = await _categories
            .FindOwnedAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (category is null)
        {
            return CategoryErrors.NotFound;
        }

        category.Edit(
            request.NameSv,
            request.NameEn,
            request.IconName,
            request.ColorHex,
            request.IsActive);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return CategorySummary.From(category);
    }
}
