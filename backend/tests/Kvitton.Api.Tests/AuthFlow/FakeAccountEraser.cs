using Kvitton.Application.Privacy;

namespace Kvitton.Api.Tests.AuthFlow;

internal sealed class FakeAccountEraser : IAccountEraser
{
    public AccountErasureOutcome Outcome { get; set; } =
        new("erased@example.com", ReceiptsErased: 0, ImagesErased: 0);

    public bool AccountGone { get; set; }

    public List<Guid> Erased { get; } = [];

    public Task<AccountErasureOutcome?> EraseAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        Erased.Add(userId);

        return Task.FromResult(AccountGone ? null : Outcome);
    }
}
