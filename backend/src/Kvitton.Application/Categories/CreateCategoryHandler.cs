using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

internal sealed class CreateCategoryHandler : IRequestHandler<CreateCategory, Result<CategorySummary>>
{
    private readonly ICategoryRepository _categories;
    private readonly IUnitOfWork _unitOfWork;

    public CreateCategoryHandler(ICategoryRepository categories, IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _categories = categories;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<CategorySummary>> HandleAsync(
        CreateCategory request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = Category.CreatePersonal(
            CategoryId.New(),
            request.UserId,
            request.NameSv,
            request.NameEn,
            request.IconName,
            request.ColorHex);

        _categories.Add(category);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return CategorySummary.From(category);
    }
}
