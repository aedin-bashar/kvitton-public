using Kvitton.Application.Common;

namespace Kvitton.Application.Categories;

public static class CategoryErrors
{
    public static Error NotFound { get; } = Error.From("category.not_found");
}
