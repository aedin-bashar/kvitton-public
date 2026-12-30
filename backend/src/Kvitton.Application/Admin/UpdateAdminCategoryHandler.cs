using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class UpdateAdminCategoryHandler
    : IRequestHandler<UpdateAdminCategory, Result<AdminCategorySummary>>
{
    private readonly IAdminCategoryStore _categories;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateAdminCategoryHandler(
        IAdminCategoryStore categories,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _categories = categories;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AdminCategorySummary>> HandleAsync(
        UpdateAdminCategory request,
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

        category.EditSystem(
            request.NameSv,
            request.NameEn,
            request.IconName,
            request.ColorHex,
            request.IsActive);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.category.updated",
            targetType: "Category",
            targetId: request.CategoryId.ToString(),
            detail: $"Updated the system category '{category.NameEn}' ({category.Key}).",
            actorEmail: request.AdminEmail,
            occurredAtUtc: _clock.UtcNow,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return AdminCategorySummary.From(category);
    }
}
