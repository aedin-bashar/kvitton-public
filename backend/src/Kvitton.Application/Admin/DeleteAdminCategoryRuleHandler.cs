using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class DeleteAdminCategoryRuleHandler : IRequestHandler<DeleteAdminCategoryRule, Result>
{
    private readonly IAdminCategoryRuleStore _rules;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteAdminCategoryRuleHandler(
        IAdminCategoryRuleStore rules,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _rules = rules;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(DeleteAdminCategoryRule request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rule = await _rules
            .FindSystemAsync(request.RuleId, cancellationToken)
            .ConfigureAwait(false);

        if (rule is null)
        {
            return AdminErrors.RuleNotFound;
        }

        _rules.Remove(rule);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.rule.deleted",
            targetType: "CategoryRule",
            targetId: request.RuleId.ToString(),
            detail: $"Deleted the system rule matching '{rule.Pattern}' ({rule.MatchType}).",
            actorEmail: request.AdminEmail,
            occurredAtUtc: _clock.UtcNow,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
