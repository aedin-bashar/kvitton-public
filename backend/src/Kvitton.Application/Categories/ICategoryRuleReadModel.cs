namespace Kvitton.Application.Categories;

public interface ICategoryRuleReadModel
{
    public Task<IReadOnlyList<LearnedRuleRow>> ListLearnedAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

public sealed record LearnedRuleRow(
    Guid RuleId,
    string? MerchantName,
    string MerchantKey,
    Guid CategoryId,
    string CategoryNameSv,
    string CategoryNameEn,
    string CategoryColorHex,
    string CategoryIconName,
    int TimesApplied,
    DateTimeOffset CreatedAtUtc);
