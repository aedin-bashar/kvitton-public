namespace Kvitton.Application.Identity;

public enum RegistrationOutcome
{
    Succeeded,

    EmailAlreadyRegistered,

    Rejected,
}

public sealed record RegistrationResult(
    RegistrationOutcome Outcome,
    Guid? UserId,
    IReadOnlyList<string> Errors)
{
    public static RegistrationResult Success(Guid userId) =>
        new(RegistrationOutcome.Succeeded, userId, []);

    public static RegistrationResult EmailAlreadyRegistered() =>
        new(RegistrationOutcome.EmailAlreadyRegistered, null, []);

    public static RegistrationResult Rejected(IReadOnlyList<string> errors) =>
        new(RegistrationOutcome.Rejected, null, errors);
}

public enum PasswordSignInOutcome
{
    SecondFactorRequired,

    Succeeded,

    InvalidCredentials,

    LockedOut,

    EmailNotConfirmed,
}

public sealed record PasswordSignInResult(
    PasswordSignInOutcome Outcome,
    Guid? UserId,
    bool EmailVerified = false)
{
    public static PasswordSignInResult Success(Guid userId, bool emailVerified) =>
        new(PasswordSignInOutcome.Succeeded, userId, emailVerified);

    public static PasswordSignInResult InvalidCredentials() =>
        new(PasswordSignInOutcome.InvalidCredentials, null);

    public static PasswordSignInResult LockedOut() =>
        new(PasswordSignInOutcome.LockedOut, null);

    public static PasswordSignInResult EmailNotConfirmed() =>
        new(PasswordSignInOutcome.EmailNotConfirmed, null);
}

public sealed record AccountSummary(
    Guid UserId,
    string Email,
    IReadOnlyList<string> Roles,
    bool EmailVerified);

public enum EmailConfirmationOutcome
{
    Succeeded,

    AlreadyVerified,

    InvalidToken,
}

public sealed record EmailConfirmationResult(EmailConfirmationOutcome Outcome)
{
    public static EmailConfirmationResult Success() =>
        new(EmailConfirmationOutcome.Succeeded);

    public static EmailConfirmationResult AlreadyVerified() =>
        new(EmailConfirmationOutcome.AlreadyVerified);

    public static EmailConfirmationResult InvalidToken() =>
        new(EmailConfirmationOutcome.InvalidToken);
}

public enum PasswordResetOutcome
{
    Succeeded,

    InvalidToken,

    Rejected,
}

public sealed record PasswordResetResult(PasswordResetOutcome Outcome, IReadOnlyList<string> Errors)
{
    public static PasswordResetResult Success() => new(PasswordResetOutcome.Succeeded, []);

    public static PasswordResetResult InvalidToken() => new(PasswordResetOutcome.InvalidToken, []);

    public static PasswordResetResult Rejected(IReadOnlyList<string> errors) =>
        new(PasswordResetOutcome.Rejected, errors);
}

public enum PasswordChangeOutcome
{
    Succeeded,

    IncorrectPassword,

    Rejected,
}

public sealed record PasswordChangeResult(PasswordChangeOutcome Outcome, IReadOnlyList<string> Errors)
{
    public static PasswordChangeResult Success() => new(PasswordChangeOutcome.Succeeded, []);

    public static PasswordChangeResult IncorrectPassword() =>
        new(PasswordChangeOutcome.IncorrectPassword, []);

    public static PasswordChangeResult Rejected(IReadOnlyList<string> errors) =>
        new(PasswordChangeOutcome.Rejected, errors);
}

public enum RoleChangeOutcome
{
    Succeeded,

    UserNotFound,

    RoleNotFound,

    Failed,
}

public sealed record RoleChangeResult(RoleChangeOutcome Outcome, IReadOnlyList<string> Errors)
{
    public static RoleChangeResult Success() => new(RoleChangeOutcome.Succeeded, []);

    public static RoleChangeResult UserNotFound() => new(RoleChangeOutcome.UserNotFound, []);

    public static RoleChangeResult RoleNotFound() => new(RoleChangeOutcome.RoleNotFound, []);

    public static RoleChangeResult Failed(IReadOnlyList<string> errors) =>
        new(RoleChangeOutcome.Failed, errors);
}
