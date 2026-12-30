using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Privacy;

internal sealed class EraseMyAccountHandler
    : IRequestHandler<EraseMyAccount, Result<AccountErasureReport>>
{
    private readonly IAccountEraser _eraser;

    public EraseMyAccountHandler(IAccountEraser eraser)
    {
        ArgumentNullException.ThrowIfNull(eraser);

        _eraser = eraser;
    }

    public async Task<Result<AccountErasureReport>> HandleAsync(
        EraseMyAccount request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var outcome = await _eraser
            .EraseAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        return outcome is null
            ? Result<AccountErasureReport>.Failure(PrivacyErrors.AccountNotFound)
            : Result<AccountErasureReport>.Success(new AccountErasureReport(
                outcome.Email,
                outcome.ReceiptsErased,
                outcome.ImagesErased));
    }
}
