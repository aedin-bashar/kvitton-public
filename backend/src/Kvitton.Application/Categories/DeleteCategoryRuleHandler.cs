using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Categories;

internal sealed class DeleteCategoryRuleHandler : IRequestHandler<DeleteCategoryRule, Result>
{
    private readonly ICategoryRuleRepository _rules;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteCategoryRuleHandler(ICategoryRuleRepository rules, IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _rules = rules;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(DeleteCategoryRule request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rule = await _rules
            .FindOwnedAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (rule is null)
        {
            return Result.Success();
        }

        _rules.Remove(rule);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
