using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;

namespace Kvitton.Application.Admin;

internal sealed class UpdateAdminCategoryRuleHandler
    : IRequestHandler<UpdateAdminCategoryRule, Result<AdminCategoryRuleSummary>>
{
    private readonly IAdminCategoryStore _categories;
    private readonly IAdminCategoryRuleStore _rules;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateAdminCategoryRuleHandler(
        IAdminCategoryStore categories,
        IAdminCategoryRuleStore rules,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _categories = categories;
        _rules = rules;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AdminCategoryRuleSummary>> HandleAsync(
        UpdateAdminCategoryRule request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rule = await _rules
            .FindSystemAsync(request.RuleId, cancellationToken)
            .ConfigureAwait(false);

        if (rule is null)
        {
            return AdminErrors.RuleNotFound;
        }

        var category = await _categories
            .FindAsync(request.CategoryId, cancellationToken)
            .ConfigureAwait(false);

        if (category is null || !category.IsSystem)
        {
            return AdminErrors.CategoryNotFound;
        }

        if (!AdminCategoryRulePattern.TryNormalise(request.MatchType, request.Pattern, out var pattern))
        {
            return ValidationErrors.Failed;
        }

        rule.EditSystem(request.CategoryId, request.MatchType, pattern!, request.Priority);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.rule.updated",
            targetType: "CategoryRule",
            targetId: request.RuleId.ToString(),
            detail: $"Updated the system rule to match '{pattern}' ({request.MatchType}) to "
                + $"'{category.NameEn}'.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: _clock.UtcNow,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return AdminCategoryRuleSummary.From(rule);
    }
}
