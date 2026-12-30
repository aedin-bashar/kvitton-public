using Kvitton.Application.Common;

namespace Kvitton.Application.Profile;

public static class ProfileErrors
{
    public static Error AccountNotFound { get; } = Error.From("auth.invalid_credentials");
}
