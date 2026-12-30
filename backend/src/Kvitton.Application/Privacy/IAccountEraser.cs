namespace Kvitton.Application.Privacy;

public interface IAccountEraser
{
    public Task<AccountErasureOutcome?> EraseAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

public sealed record AccountErasureOutcome(string Email, int ReceiptsErased, int ImagesErased);
