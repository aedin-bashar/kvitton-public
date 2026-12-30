using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

public sealed record ListCategories(Guid UserId, bool IncludeRetired = false)
    : IRequest<Result<IReadOnlyList<CategorySummary>>>;

public sealed record CategorySummary(
    Guid Id,
    string Key,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    int SortOrder,
    bool IsSystem,
    bool IsActive)
{
    public static CategorySummary From(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);

        return new CategorySummary(
            category.Id.Value,
            category.Key,
            category.NameSv,
            category.NameEn,
            category.IconName,
            category.ColorHex,
            category.SortOrder,
            category.IsSystem,
            category.IsActive);
    }
}
