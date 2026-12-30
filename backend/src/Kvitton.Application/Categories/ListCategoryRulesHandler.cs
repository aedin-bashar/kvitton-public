using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Categories;

internal sealed class ListCategoryRulesHandler
    : IRequestHandler<ListCategoryRules, Result<IReadOnlyList<LearnedRuleRow>>>
{
    private readonly ICategoryRuleReadModel _rules;

    public ListCategoryRulesHandler(ICategoryRuleReadModel rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        _rules = rules;
    }

    public async Task<Result<IReadOnlyList<LearnedRuleRow>>> HandleAsync(
        ListCategoryRules request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rows = await _rules
            .ListLearnedAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        return Result<IReadOnlyList<LearnedRuleRow>>.Success(rows);
    }
}
