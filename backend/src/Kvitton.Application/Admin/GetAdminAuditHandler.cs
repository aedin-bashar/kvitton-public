using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminAuditHandler : IRequestHandler<GetAdminAudit, Result<AdminAuditPage>>
{
    private readonly IAdminAuditReadModel _audit;

    public GetAdminAuditHandler(IAdminAuditReadModel audit)
    {
        ArgumentNullException.ThrowIfNull(audit);

        _audit = audit;
    }

    public async Task<Result<AdminAuditPage>> HandleAsync(
        GetAdminAudit request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await _audit
            .ListAsync(
                new AdminAuditListCriteria(request.Search, request.Skip, request.PageSize),
                cancellationToken)
            .ConfigureAwait(false);

        return page;
    }
}
