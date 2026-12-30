using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

internal sealed class CreateAdminCategoryRuleHandler
    : IRequestHandler<CreateAdminCategoryRule, Result<AdminCategoryRuleSummary>>
{
    private readonly IAdminCategoryStore _categories;
    private readonly IAdminCategoryRuleStore _rules;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public CreateAdminCategoryRuleHandler(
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
        CreateAdminCategoryRule request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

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

        var nowUtc = _clock.UtcNow;

        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(),
            request.CategoryId,
            request.MatchType,
            pattern!,
            request.Priority,
            nowUtc);

        _rules.Add(rule);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.rule.created",
            targetType: "CategoryRule",
            targetId: rule.Id.ToString(),
            detail: $"Created a system rule matching '{pattern}' ({request.MatchType}) to "
                + $"'{category.NameEn}'.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return AdminCategoryRuleSummary.From(rule);
    }
}
