using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminSettingsHandler : IRequestHandler<GetAdminSettings, Result<AdminSettings>>
{
    private readonly IAdminSettingsStore _store;

    public GetAdminSettingsHandler(IAdminSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
    }

    public async Task<Result<AdminSettings>> HandleAsync(
        GetAdminSettings request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await _store.ReadAsync(cancellationToken).ConfigureAwait(false);
    }
}
