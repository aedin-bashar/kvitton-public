using Kvitton.Application.Common;

namespace Kvitton.Application.Privacy;

public static class PrivacyErrors
{
    public static Error AccountNotFound { get; } = Error.From("auth.invalid_credentials");
}
