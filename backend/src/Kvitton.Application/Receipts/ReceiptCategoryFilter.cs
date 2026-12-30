using Kvitton.Domain.Categories;

namespace Kvitton.Application.Receipts;

public enum ReceiptCategoryFilterKind
{
    Any = 0,

    Uncategorised = 1,

    Specific = 2,
}

public readonly record struct ReceiptCategoryFilter
{
    private ReceiptCategoryFilter(ReceiptCategoryFilterKind kind, CategoryId? categoryId)
    {
        Kind = kind;
        CategoryId = categoryId;
    }

    public static readonly ReceiptCategoryFilter Any =
        new(ReceiptCategoryFilterKind.Any, null);

    public static readonly ReceiptCategoryFilter Uncategorised =
        new(ReceiptCategoryFilterKind.Uncategorised, null);

    public static ReceiptCategoryFilter For(CategoryId categoryId) =>
        new(ReceiptCategoryFilterKind.Specific, categoryId);

    public ReceiptCategoryFilterKind Kind { get; }

    public CategoryId? CategoryId { get; }
}
