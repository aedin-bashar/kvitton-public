using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminCategoryRulesHandler
    : IRequestHandler<ListAdminCategoryRules, Result<AdminCategoryRulePage>>
{
    private readonly IAdminCategoryRuleReadModel _rules;

    public ListAdminCategoryRulesHandler(IAdminCategoryRuleReadModel rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        _rules = rules;
    }

    public async Task<Result<AdminCategoryRulePage>> HandleAsync(
        ListAdminCategoryRules request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await _rules
            .ListAsync(
                new AdminCategoryRuleListCriteria(
                    request.CategoryId,
                    request.Search,
                    request.Skip,
                    request.PageSize),
                cancellationToken)
            .ConfigureAwait(false);

        return page;
    }
}
