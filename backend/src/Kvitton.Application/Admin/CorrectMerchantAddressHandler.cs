using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Admin;

internal sealed class CorrectMerchantAddressHandler : IRequestHandler<CorrectMerchantAddress, Result>
{
    private readonly IAdminMerchantStore _merchants;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public CorrectMerchantAddressHandler(
        IAdminMerchantStore merchants,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _merchants = merchants;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(
        CorrectMerchantAddress request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var merchant = await _merchants
            .FindAsync(request.MerchantId, cancellationToken)
            .ConfigureAwait(false);

        if (merchant is null)
        {
            return AdminErrors.MerchantNotFound;
        }

        CountryCode? country = null;

        if (!string.IsNullOrWhiteSpace(request.CountryCode))
        {
            _ = CountryCode.TryFrom(request.CountryCode, out country);
        }

        merchant.CorrectAddress(request.Street, request.PostalCode, request.City, country);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.merchant.address_corrected",
            targetType: "Merchant",
            targetId: request.MerchantId.ToString(),
            detail: $"Corrected the address for '{merchant.CanonicalName}' and re-queued it for geocoding.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: _clock.UtcNow,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
