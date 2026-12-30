using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public sealed record ListAdminCategories : IRequest<Result<IReadOnlyList<AdminCategorySummary>>>;

public sealed record AdminCategorySummary(
    Guid Id,
    string Key,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    int SortOrder,
    bool IsActive)
{
    internal static AdminCategorySummary From(Category category) => new(
        category.Id.Value,
        category.Key,
        category.NameSv,
        category.NameEn,
        category.IconName,
        category.ColorHex,
        category.SortOrder,
        category.IsActive);
}
