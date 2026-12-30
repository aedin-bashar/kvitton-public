namespace Kvitton.Application.Identity;

public sealed record LoginContext(Guid BrowserId, string? Code);

public sealed record SecurityOverview(DateTimeOffset? PasswordChangedAtUtc);

public interface IAccountSecurity
{
    public Task<SecurityOverview?> ReadAsync(Guid userId, CancellationToken cancellationToken);
}
