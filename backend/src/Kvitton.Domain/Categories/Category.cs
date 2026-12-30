using System.Text.RegularExpressions;
using Kvitton.Domain.Common;

namespace Kvitton.Domain.Categories;

public sealed class Category : AggregateRoot<CategoryId>
{
    public const int KeyMaxLength = 60;

    public const int PersonalSortOrder = 1000;

    public const int NameMaxLength = 100;

    public const int IconNameMaxLength = 100;

    public static readonly CategoryId FallbackId = new(new Guid("184c5d3e-4a46-4d6e-a2bf-a9fc3848cf06"));

    private static readonly Regex ColorHexPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private Category()
    {
    }

    private Category(
        CategoryId id,
        string key,
        string nameSv,
        string nameEn,
        string iconName,
        string colorHex,
        int sortOrder,
        Guid? userId)
        : base(id)
    {
        Key = key;
        NameSv = nameSv;
        NameEn = nameEn;
        IconName = iconName;
        ColorHex = colorHex;
        IsSystem = userId is null;
        UserId = userId;
        SortOrder = sortOrder;
        IsActive = true;
    }

    public CategoryId? ParentCategoryId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public string NameSv { get; private set; } = string.Empty;

    public string NameEn { get; private set; } = string.Empty;

    public string IconName { get; private set; } = string.Empty;

    public string ColorHex { get; private set; } = string.Empty;

    public bool IsSystem { get; private set; }

    public Guid? UserId { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public static Category CreateSystem(
        CategoryId id,
        string key,
        string nameSv,
        string nameEn,
        string iconName,
        string colorHex,
        int sortOrder)
    {
        return new Category(
            id,
            RequireKey(key),
            RequireName(nameSv, nameof(nameSv)),
            RequireName(nameEn, nameof(nameEn)),
            RequireIconName(iconName),
            RequireColorHex(colorHex),
            sortOrder,
            userId: null);
    }

    public static Category CreatePersonal(
        CategoryId id,
        Guid userId,
        string nameSv,
        string nameEn,
        string iconName,
        string colorHex)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException(
                "A personal category must belong to a real user.",
                nameof(userId));
        }

        return new Category(
            id,
            $"custom-{id.Value:N}"[..15],
            RequireName(nameSv, nameof(nameSv)),
            RequireName(nameEn, nameof(nameEn)),
            RequireIconName(iconName),
            RequireColorHex(colorHex),
            PersonalSortOrder,
            userId);
    }

    public void Edit(string nameSv, string nameEn, string iconName, string colorHex, bool isActive)
    {
        if (IsSystem)
        {
            throw new InvalidOperationException(
                "Only a personal category can be edited; a system category is reference data.");
        }

        NameSv = RequireName(nameSv, nameof(nameSv));
        NameEn = RequireName(nameEn, nameof(nameEn));
        IconName = RequireIconName(iconName);
        ColorHex = RequireColorHex(colorHex);
        IsActive = isActive;
    }

    public void EditSystem(string nameSv, string nameEn, string iconName, string colorHex, bool isActive)
    {
        if (!IsSystem)
        {
            throw new InvalidOperationException(
                "Only a system category can be edited this way; a personal category uses Edit.");
        }

        NameSv = RequireName(nameSv, nameof(nameSv));
        NameEn = RequireName(nameEn, nameof(nameEn));
        IconName = RequireIconName(iconName);
        ColorHex = RequireColorHex(colorHex);
        IsActive = isActive;
    }

    private static string RequireKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("A category key is required.", nameof(key));
        }

        var trimmed = key.Trim();

        if (trimmed.Length > KeyMaxLength)
        {
            throw new ArgumentException(
                $"A category key cannot be longer than {KeyMaxLength} characters.",
                nameof(key));
        }

        return trimmed;
    }

    private static string RequireName(string name, string paramName)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A category name is required.", paramName);
        }

        var trimmed = name.Trim();

        if (trimmed.Length > NameMaxLength)
        {
            throw new ArgumentException(
                $"A category name cannot be longer than {NameMaxLength} characters.",
                paramName);
        }

        return trimmed;
    }

    private static string RequireIconName(string iconName)
    {
        if (string.IsNullOrWhiteSpace(iconName))
        {
            throw new ArgumentException("An icon name is required.", nameof(iconName));
        }

        var trimmed = iconName.Trim();

        if (trimmed.Length > IconNameMaxLength)
        {
            throw new ArgumentException(
                $"An icon name cannot be longer than {IconNameMaxLength} characters.",
                nameof(iconName));
        }

        return trimmed;
    }

    private static string RequireColorHex(string colorHex)
    {
        if (colorHex is null || !ColorHexPattern.IsMatch(colorHex))
        {
            throw new ArgumentException(
                "A category colour must be '#' followed by six hex digits, e.g. '#0d9488'.",
                nameof(colorHex));
        }

        return colorHex;
    }
}
