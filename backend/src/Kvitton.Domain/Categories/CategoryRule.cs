using Kvitton.Domain.Common;

namespace Kvitton.Domain.Categories;

public sealed class CategoryRule : AggregateRoot<CategoryRuleId>
{
    public const int PatternMaxLength = 200;

    private CategoryRule()
    {
    }

    private CategoryRule(
        CategoryRuleId id,
        CategoryRuleScope scope,
        Guid? userId,
        CategoryId categoryId,
        CategoryRuleMatchType matchType,
        string pattern,
        int priority,
        DateTimeOffset createdAtUtc)
        : base(id)
    {
        Scope = scope;
        UserId = userId;
        CategoryId = categoryId;
        MatchType = matchType;
        Pattern = pattern;
        Priority = priority;
        CreatedAtUtc = createdAtUtc;
        TimesApplied = 0;
    }

    public CategoryRuleScope Scope { get; private set; }

    public Guid? UserId { get; private set; }

    public CategoryId CategoryId { get; private set; }

    public CategoryRuleMatchType MatchType { get; private set; }

    public string Pattern { get; private set; } = string.Empty;

    public int Priority { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public int TimesApplied { get; private set; }

    public static CategoryRule CreateSystem(
        CategoryRuleId id,
        CategoryId categoryId,
        CategoryRuleMatchType matchType,
        string pattern,
        int priority,
        DateTimeOffset createdAtUtc)
    {
        return new CategoryRule(
            id,
            CategoryRuleScope.System,
            userId: null,
            categoryId,
            matchType,
            RequirePattern(pattern),
            priority,
            createdAtUtc.ToUniversalTime());
    }

    public static CategoryRule CreateUserRule(
        CategoryRuleId id,
        Guid userId,
        CategoryId categoryId,
        string normalisedMerchantKey,
        DateTimeOffset createdAtUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException(
                "A learned category rule must belong to a real user.",
                nameof(userId));
        }

        return new CategoryRule(
            id,
            CategoryRuleScope.User,
            userId,
            categoryId,
            CategoryRuleMatchType.MerchantExact,
            RequirePattern(normalisedMerchantKey),
            priority: 0,
            createdAtUtc.ToUniversalTime());
    }

    public void ReassignCategory(CategoryId categoryId)
    {
        if (Scope is not CategoryRuleScope.User)
        {
            throw new InvalidOperationException(
                "Only a user's own rule can be reassigned; a system rule is reference data.");
        }

        CategoryId = categoryId;
    }

    public void RecordApplication()
    {
        TimesApplied++;
    }

    public void EditSystem(
        CategoryId categoryId,
        CategoryRuleMatchType matchType,
        string pattern,
        int priority)
    {
        if (Scope is not CategoryRuleScope.System)
        {
            throw new InvalidOperationException(
                "Only a system rule can be edited this way; a user's own rule uses ReassignCategory.");
        }

        CategoryId = categoryId;
        MatchType = matchType;
        Pattern = RequirePattern(pattern);
        Priority = priority;
    }

    private static string RequirePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            throw new ArgumentException("A category rule pattern is required.", nameof(pattern));
        }

        var trimmed = pattern.Trim();

        if (trimmed.Length > PatternMaxLength)
        {
            throw new ArgumentException(
                $"A category rule pattern cannot be longer than {PatternMaxLength} characters.",
                nameof(pattern));
        }

        return trimmed;
    }
}
