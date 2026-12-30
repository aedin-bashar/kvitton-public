namespace Kvitton.Application.Admin;

public interface IAdminAuditReadModel
{
    public Task<AdminAuditPage> ListAsync(
        AdminAuditListCriteria criteria,
        CancellationToken cancellationToken = default);
}

public sealed record AdminAuditListCriteria(string? Search, int Skip, int Take);

public sealed record AdminAuditPage(IReadOnlyList<AdminAuditRow> Rows, int TotalCount);

public sealed record AdminAuditRow(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string ActorEmail,
    string Action,
    string TargetType,
    string TargetId,
    string Detail,
    string? IpAddress);
