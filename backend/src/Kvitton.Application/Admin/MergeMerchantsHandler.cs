using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class MergeMerchantsHandler
    : IRequestHandler<MergeMerchants, Result<MerchantMergeOutcome>>
{
    private readonly IAdminMerchantStore _merchants;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;

    public MergeMerchantsHandler(
        IAdminMerchantStore merchants,
        IAuditLog auditLog,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);

        _merchants = merchants;
        _auditLog = auditLog;
        _clock = clock;
    }

    public async Task<Result<MerchantMergeOutcome>> HandleAsync(
        MergeMerchants request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var survivor = await _merchants
            .FindAsync(request.SurvivorId, cancellationToken)
            .ConfigureAwait(false);

        if (survivor is null)
        {
            return AdminErrors.MerchantNotFound;
        }

        var duplicate = await _merchants
            .FindAsync(request.DuplicateId, cancellationToken)
            .ConfigureAwait(false);

        if (duplicate is null)
        {
            return AdminErrors.MerchantNotFound;
        }

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.merchant.merged",
            targetType: "Merchant",
            targetId: request.SurvivorId.ToString(),
            detail: $"Merged '{duplicate.CanonicalName}' ({duplicate.Id}) into '{survivor.CanonicalName}' "
                + $"({survivor.Id}); its receipts and learned rules now name the survivor.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: _clock.UtcNow,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        var counts = await _merchants
            .MergeAsync(survivor, duplicate, cancellationToken)
            .ConfigureAwait(false);

        return new MerchantMergeOutcome(
            request.SurvivorId.Value,
            counts.ReceiptsRepointed,
            counts.RulesRepointed);
    }
}
