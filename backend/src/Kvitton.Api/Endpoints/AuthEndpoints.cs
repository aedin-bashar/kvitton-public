using Kvitton.Api.RateLimiting;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record RegisterRequest(string Email, string Password);

public sealed record RegisterResponse(Guid UserId, string Email);

public sealed record LoginRequest(string Email, string Password, bool RememberMe = false, string? Code = null);

public sealed record LoginResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    Guid UserId,
    string Email,
    IReadOnlyList<string> Roles);

public sealed record VerifyEmailRequest(Guid UserId, string Token);

public sealed record VerifyEmailResponse(bool AlreadyVerified);

public sealed record ResendVerificationRequest(string Email);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record SessionResponse(
    Guid Id,
    string? DeviceLabel,
    string IpAddress,
    DateTimeOffset LastActiveAtUtc,
    DateTimeOffset ExpiresAtUtc,
    bool IsCurrent);

public static class AuthEndpoints
{
    private const string LoggerCategory = "Kvitton.Api.Endpoints.AuthEndpoints";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints
            .MapGroup("/api/auth")
            .RequireRateLimiting(KvittonRateLimitPolicies.Auth);

        group.MapPost("/register", RegisterAsync)
            .WithName("Register")
            .AllowAnonymous()
            .RequireRateLimiting(KvittonRateLimitPolicies.AuthEmail);

        group.MapPost("/login", LoginAsync)
            .WithName("Login")
            .AllowAnonymous();

        group.MapPost("/refresh", RefreshAsync)
            .WithName("Refresh")
            .AllowAnonymous();

        group.MapPost("/logout", LogoutAsync)
            .WithName("Logout")
            .AllowAnonymous();

        group.MapPost("/verify-email", VerifyEmailAsync)
            .WithName("VerifyEmail")
            .AllowAnonymous();

        group.MapPost("/resend-verification", ResendVerificationAsync)
            .WithName("ResendVerification")
            .AllowAnonymous()
            .RequireRateLimiting(KvittonRateLimitPolicies.AuthEmail);

        group.MapPost("/forgot-password", ForgotPasswordAsync)
            .WithName("ForgotPassword")
            .AllowAnonymous()
            .RequireRateLimiting(KvittonRateLimitPolicies.AuthEmail);

        group.MapPost("/reset-password", ResetPasswordAsync)
            .WithName("ResetPassword")
            .AllowAnonymous();

        group.MapGet("/sessions", GetSessionsAsync)
            .WithName("GetSessions")
            .RequireAuthorization();

        group.MapDelete("/sessions/{sessionId:guid}", RevokeSessionAsync)
            .WithName("RevokeSession")
            .RequireAuthorization();

        group.MapPost("/change-password", ChangePasswordAsync)
            .WithName("ChangePassword")
            .RequireAuthorization();

        group.MapPost("/logout-all", LogoutEverywhereAsync)
            .WithName("LogoutAll")
            .RequireAuthorization();

        group.MapSecurityEndpoints();
        return group;
    }

    internal static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        IIdentityService identityService,
        IAdminSettingsStore adminSettings,
        IEmailVerificationSender verificationSender,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(identityService);
        ArgumentNullException.ThrowIfNull(adminSettings);
        ArgumentNullException.ThrowIfNull(verificationSender);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return ValidationFailed(new Dictionary<string, string[]>
            {
                ["email"] = string.IsNullOrWhiteSpace(request.Email)
                    ? ["An email address is required."]
                    : [],
                ["password"] = string.IsNullOrWhiteSpace(request.Password)
                    ? ["A password is required."]
                    : [],
            });
        }

        var settings = await adminSettings.ReadAsync(cancellationToken).ConfigureAwait(false);

        if (!settings.SignupOpen)
        {
            return SignupClosed();
        }

        var email = request.Email.Trim();

        var result = await identityService
            .RegisterAsync(email, request.Password, cancellationToken)
            .ConfigureAwait(false);

        switch (result.Outcome)
        {
            case RegistrationOutcome.Succeeded:
                var userId = result.UserId!.Value;

                await GrantDefaultRoleAsync(userId, identityService, loggerFactory, cancellationToken)
                    .ConfigureAwait(false);

                await SendVerificationEmailAsync(
                        email,
                        userId,
                        verificationSender,
                        loggerFactory,
                        cancellationToken)
                    .ConfigureAwait(false);

                return TypedResults.Created((string?)null, new RegisterResponse(userId, email));

            case RegistrationOutcome.EmailAlreadyRegistered:
                return TypedResults.Problem(
                    title: "Email already registered",
                    detail: "An account already exists for that email address.",
                    statusCode: StatusCodes.Status409Conflict,
                    extensions: new Dictionary<string, object?>
                    {
                        ["errorCode"] = "auth.email_already_registered",
                    });

            case RegistrationOutcome.Rejected:
            default:
                return ValidationFailed(new Dictionary<string, string[]>
                {
                    ["password"] = [.. result.Errors],
                });
        }
    }

    internal static async Task<IResult> LoginAsync(
        LoginRequest request,
        IIdentityService identityService,
        IAccessTokenIssuer accessTokenIssuer,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(identityService);
        ArgumentNullException.ThrowIfNull(accessTokenIssuer);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return InvalidCredentials();
        }

        var email = request.Email.Trim();

        const string browserCookie = "kvitton_browser";
        var known = Guid.TryParse(httpContext.Request.Cookies[browserCookie], out var browserId);
        var login = new LoginContext(known ? browserId : Guid.NewGuid(), request.Code);
        var signIn = await identityService
            .CheckPasswordAsync(email, request.Password, login, cancellationToken)
            .ConfigureAwait(false);

        switch (signIn.Outcome)
        {
            case PasswordSignInOutcome.SecondFactorRequired:
                return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.second_factor_required" });

            case PasswordSignInOutcome.LockedOut:
                return TypedResults.Problem(
                    title: "Account locked",
                    detail: "Too many failed sign-in attempts. Try again shortly.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?>
                    {
                        ["errorCode"] = "auth.account_locked",
                    });

            case PasswordSignInOutcome.EmailNotConfirmed:
                return TypedResults.Problem(
                    title: "Email not verified",
                    detail: "Verify your email address before signing in.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?>
                    {
                        ["errorCode"] = "auth.email_not_verified",
                    });

            case PasswordSignInOutcome.Succeeded:
                break;

            case PasswordSignInOutcome.InvalidCredentials:
            default:
                return InvalidCredentials();
        }

        var userId = signIn.UserId!.Value;

        var roles = await identityService
            .GetRolesAsync(userId, cancellationToken)
            .ConfigureAwait(false);

        var refreshToken = await refreshTokenService
            .IssueAsync(
                userId,
                request.RememberMe,
                DescribeCaller(httpContext),
                DescribeDevice(httpContext),
                cancellationToken)
            .ConfigureAwait(false);

        var accessToken = accessTokenIssuer.Issue(userId, email, roles, signIn.EmailVerified, refreshToken.SessionKey);
        RefreshTokenCookie.Append(httpContext.Response, refreshToken);
        if (!known)
        {
            httpContext.Response.Cookies.Append(browserCookie, login.BrowserId.ToString(), new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = RefreshTokenCookie.Path,
                MaxAge = TimeSpan.FromDays(180),
            });
        }

        return TypedResults.Ok(new LoginResponse(
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            userId,
            email,
            roles));
    }

    internal static async Task<IResult> RefreshAsync(
        IIdentityService identityService,
        IAccessTokenIssuer accessTokenIssuer,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identityService);
        ArgumentNullException.ThrowIfNull(accessTokenIssuer);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        var presented = httpContext.Request.Cookies[RefreshTokenCookie.Name];

        if (string.IsNullOrWhiteSpace(presented))
        {
            RefreshTokenCookie.Delete(httpContext.Response);

            return InvalidCredentials();
        }

        var rotation = await refreshTokenService
            .RotateAsync(
                presented,
                DescribeCaller(httpContext),
                DescribeDevice(httpContext),
                cancellationToken)
            .ConfigureAwait(false);

        if (rotation.Outcome != RefreshTokenRotationOutcome.Succeeded)
        {
            return RejectRefresh(rotation, httpContext, loggerFactory);
        }

        var account = await identityService
            .GetAccountAsync(rotation.UserId!.Value, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
        {
            RefreshTokenCookie.Delete(httpContext.Response);

            return InvalidCredentials();
        }

        var accessToken = accessTokenIssuer.Issue(
            account.UserId,
            account.Email,
            account.Roles,
            account.EmailVerified,
            rotation.Token!.SessionKey);

        RefreshTokenCookie.Append(httpContext.Response, rotation.Token!);

        return TypedResults.Ok(new LoginResponse(
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            account.UserId,
            account.Email,
            account.Roles));
    }

    private static IResult RejectRefresh(
        RefreshTokenRotationResult rotation,
        HttpContext httpContext,
        ILoggerFactory loggerFactory)
    {
        RefreshTokenCookie.Delete(httpContext.Response);

        switch (rotation.Outcome)
        {
            case RefreshTokenRotationOutcome.Reused:
                loggerFactory
                    .CreateLogger(LoggerCategory)
                    .Log(
                        rotation.RevokedTokenCount > 0 ? LogLevel.Warning : LogLevel.Information,
                        "A revoked refresh token was presented for {UserId} from {CallerIp}. " +
                        "Revoked {RevokedTokenCount} live token(s) in that family; every session " +
                        "on that chain is now signed out (spec §8.1). None revoked means the family " +
                        "was already dead — a logged-out or revoked device retrying, or a second " +
                        "attempt with a token that has nothing left to take.",
                        rotation.UserId,
                        DescribeCaller(httpContext),
                        rotation.RevokedTokenCount);

                return TypedResults.Problem(
                    title: "Session ended",
                    detail: "This session was ended for security reasons. Sign in again.",
                    statusCode: StatusCodes.Status401Unauthorized,
                    extensions: new Dictionary<string, object?>
                    {
                        ["errorCode"] = "auth.refresh_token_reused",
                    });

            case RefreshTokenRotationOutcome.Expired:
                return TypedResults.Problem(
                    title: "Session expired",
                    detail: "This session has expired. Sign in again.",
                    statusCode: StatusCodes.Status401Unauthorized,
                    extensions: new Dictionary<string, object?>
                    {
                        ["errorCode"] = "auth.token_expired",
                    });

            case RefreshTokenRotationOutcome.NotFound:
            default:
                return InvalidCredentials();
        }
    }

    internal static async Task<IResult> LogoutAsync(
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        var presented = httpContext.Request.Cookies[RefreshTokenCookie.Name];

        RefreshTokenCookie.Delete(httpContext.Response);

        if (string.IsNullOrWhiteSpace(presented))
        {
            return TypedResults.NoContent();
        }

        var revocation = await refreshTokenService
            .RevokeSessionByTokenAsync(presented, cancellationToken)
            .ConfigureAwait(false);

        if (revocation.RevokedTokenCount == 0)
        {
            loggerFactory
                .CreateLogger(LoggerCategory)
                .LogDebug("Logout presented a refresh token that was not live. Nothing to revoke.");
        }

        return TypedResults.NoContent();
    }

    internal static async Task<IResult> VerifyEmailAsync(
        VerifyEmailRequest request,
        IIdentityService identityService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(identityService);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (request.UserId == Guid.Empty || string.IsNullOrWhiteSpace(request.Token))
        {
            return InvalidVerificationToken();
        }

        var result = await identityService
            .ConfirmEmailAsync(request.UserId, request.Token, cancellationToken)
            .ConfigureAwait(false);

        switch (result.Outcome)
        {
            case EmailConfirmationOutcome.Succeeded:
                loggerFactory
                    .CreateLogger(LoggerCategory)
                    .LogInformation("Verified the email address for {UserId}.", request.UserId);

                return TypedResults.Ok(new VerifyEmailResponse(AlreadyVerified: false));

            case EmailConfirmationOutcome.AlreadyVerified:
                return TypedResults.Ok(new VerifyEmailResponse(AlreadyVerified: true));

            case EmailConfirmationOutcome.InvalidToken:
            default:
                loggerFactory
                    .CreateLogger(LoggerCategory)
                    .LogInformation(
                        "Rejected an email verification token for {UserId}. Expired, already " +
                        "superseded, meant for another account, or no such account — the four are " +
                        "not distinguishable here.",
                        request.UserId);

                return InvalidVerificationToken();
        }
    }

    internal static async Task<IResult> ResendVerificationAsync(
        ResendVerificationRequest request,
        IEmailVerificationSender verificationSender,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(verificationSender);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return TypedResults.NoContent();
        }

        await SendVerificationEmailAsync(
                request.Email.Trim(),
                userId: null,
                verificationSender,
                loggerFactory,
                cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    internal static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        IPasswordResetSender resetSender,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(resetSender);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return TypedResults.Ok();
        }

        try
        {
            await resetSender.SendAsync(request.Email.Trim(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            loggerFactory
                .CreateLogger(LoggerCategory)
                .LogWarning(
                    exception,
                    "Could not send a password reset email. The caller was told nothing, because " +
                    "spec §8.1 requires this endpoint to answer identically either way. Nothing " +
                    "has changed on the account and the user can ask again.");
        }

        return TypedResults.Ok();
    }

    internal static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest request,
        IIdentityService identityService,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(identityService);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return ValidationFailed(new Dictionary<string, string[]>
            {
                ["newPassword"] = ["A new password is required."],
            });
        }

        if (request.UserId == Guid.Empty || string.IsNullOrWhiteSpace(request.Token))
        {
            return InvalidResetToken();
        }

        var result = await identityService
            .ResetPasswordAsync(request.UserId, request.Token, request.NewPassword, cancellationToken)
            .ConfigureAwait(false);

        switch (result.Outcome)
        {
            case PasswordResetOutcome.Rejected:
                return ValidationFailed(new Dictionary<string, string[]>
                {
                    ["newPassword"] = [.. result.Errors],
                });

            case PasswordResetOutcome.Succeeded:
                break;

            case PasswordResetOutcome.InvalidToken:
            default:
                loggerFactory
                    .CreateLogger(LoggerCategory)
                    .LogInformation(
                        "Rejected a password reset token for {UserId}. Expired, already spent, " +
                        "meant for another account, or no such account — the four are not " +
                        "distinguishable here.",
                        request.UserId);

                return InvalidResetToken();
        }

        var revoked = await refreshTokenService
            .RevokeAllSessionsAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        RefreshTokenCookie.Delete(httpContext.Response);

        await identityService.PasswordChangedAsync(request.UserId, cancellationToken).ConfigureAwait(false);

        loggerFactory
            .CreateLogger(LoggerCategory)
            .LogInformation(
                "Reset the password for {UserId} and ended {RevokedTokenCount} live session(s).",
                request.UserId,
                revoked);

        return TypedResults.Ok();
    }

    private static async Task SendVerificationEmailAsync(
        string email,
        Guid? userId,
        IEmailVerificationSender verificationSender,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        try
        {
            await verificationSender.SendAsync(email, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            loggerFactory
                .CreateLogger(LoggerCategory)
                .LogWarning(
                    exception,
                    "Could not send a verification email (account {Account}). The account is " +
                    "usable and can browse, but cannot upload until the address is verified " +
                    "(spec §8.1); POST /api/auth/resend-verification is the way to retry.",
                    userId?.ToString() ?? "unknown");
        }
    }

    internal static async Task<IResult> GetSessionsAsync(
        ICurrentUser currentUser,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } userId)
        {
            return InvalidCredentials();
        }

        var sessions = await refreshTokenService
            .GetSessionsAsync(userId, httpContext.Request.Cookies[RefreshTokenCookie.Name], cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyList<SessionResponse>>(
        [
            .. sessions.Select(session => new SessionResponse(
                session.SessionId,
                session.DeviceLabel,
                session.CreatedByIp,
                session.LastActiveAtUtc,
                session.ExpiresAtUtc,
                session.IsCurrent)),
        ]);
    }

    internal static async Task<IResult> RevokeSessionAsync(
        Guid sessionId,
        ICurrentUser currentUser,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (currentUser.UserId is not { } userId)
        {
            return InvalidCredentials();
        }

        var revocation = await refreshTokenService
            .RevokeSessionAsync(
                userId,
                sessionId,
                httpContext.Request.Cookies[RefreshTokenCookie.Name],
                cancellationToken)
            .ConfigureAwait(false);

        if (revocation.EndedCurrentSession)
        {
            RefreshTokenCookie.Delete(httpContext.Response);
        }

        if (revocation.RevokedTokenCount > 0)
        {
            loggerFactory
                .CreateLogger(LoggerCategory)
                .LogInformation(
                    "Revoked session {SessionId} for {UserId} at the user's request. " +
                    "{RevokedTokenCount} live token(s) ended.",
                    sessionId,
                    userId,
                    revocation.RevokedTokenCount);
        }

        return TypedResults.NoContent();
    }

    internal static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        ICurrentUser currentUser,
        IIdentityService identityService,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(identityService);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (currentUser.UserId is not { } userId)
        {
            return InvalidCredentials();
        }

        if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
            string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return ValidationFailed(new Dictionary<string, string[]>
            {
                ["currentPassword"] = string.IsNullOrWhiteSpace(request.CurrentPassword)
                    ? ["Your current password is required."]
                    : [],
                ["newPassword"] = string.IsNullOrWhiteSpace(request.NewPassword)
                    ? ["A new password is required."]
                    : [],
            });
        }

        var result = await identityService
            .ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, cancellationToken)
            .ConfigureAwait(false);

        switch (result.Outcome)
        {
            case PasswordChangeOutcome.IncorrectPassword:
                return ValidationFailed(new Dictionary<string, string[]>
                {
                    ["currentPassword"] = ["That password is not correct."],
                });

            case PasswordChangeOutcome.Rejected:
                return ValidationFailed(new Dictionary<string, string[]>
                {
                    ["newPassword"] = [.. result.Errors],
                });

            case PasswordChangeOutcome.Succeeded:
            default:
                break;
        }

        var revoked = await refreshTokenService
            .RevokeOtherSessionsAsync(
                userId,
                httpContext.Request.Cookies[RefreshTokenCookie.Name],
                cancellationToken)
            .ConfigureAwait(false);

        await identityService.PasswordChangedAsync(userId, cancellationToken).ConfigureAwait(false);

        loggerFactory
            .CreateLogger(LoggerCategory)
            .LogInformation(
                "Changed the password for {UserId} and ended {RevokedTokenCount} other live " +
                "session(s). This session was kept.",
                userId,
                revoked);

        return TypedResults.Ok();
    }

    internal static async Task<IResult> LogoutEverywhereAsync(
        ICurrentUser currentUser,
        IRefreshTokenService refreshTokenService,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(refreshTokenService);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (currentUser.UserId is not { } userId)
        {
            return InvalidCredentials();
        }

        var revoked = await refreshTokenService
            .RevokeAllSessionsAsync(userId, cancellationToken)
            .ConfigureAwait(false);

        RefreshTokenCookie.Delete(httpContext.Response);

        if (revoked > 0)
        {
            loggerFactory
                .CreateLogger(LoggerCategory)
                .LogInformation(
                    "Ended every session for {UserId} at the user's request. " +
                    "{RevokedTokenCount} live token(s) revoked, this one among them.",
                    userId,
                    revoked);
        }

        return TypedResults.NoContent();
    }

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string? DescribeDevice(HttpContext httpContext)
    {
        var userAgent = httpContext.Request.Headers.UserAgent.ToString();

        return string.IsNullOrWhiteSpace(userAgent) ? null : userAgent;
    }

    private static IResult InvalidVerificationToken() =>
        TypedResults.Problem(
            title: "Verification link is no longer valid",
            detail: "This verification link has expired or has already been used. Request a new one.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = "auth.token_expired",
            });

    private static IResult InvalidResetToken() =>
        TypedResults.Problem(
            title: "Reset link is no longer valid",
            detail: "This password reset link has expired or has already been used. Request a new one.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = "auth.token_expired",
            });

    private static IResult InvalidCredentials() =>
        TypedResults.Problem(
            title: "Invalid credentials",
            detail: "That email address and password do not match an account.",
            statusCode: StatusCodes.Status401Unauthorized,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = "auth.invalid_credentials",
            });

    private static IResult SignupClosed() =>
        TypedResults.Problem(
            title: "Registration is closed",
            detail: "Kvitton is not accepting new accounts right now.",
            statusCode: StatusCodes.Status403Forbidden,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = "auth.signup_closed",
            });

    private static async Task GrantDefaultRoleAsync(
        Guid userId,
        IIdentityService identityService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var roleResult = await identityService
            .AddToRoleAsync(userId, KvittonRoles.User, cancellationToken)
            .ConfigureAwait(false);

        if (roleResult.Outcome == RoleChangeOutcome.Succeeded)
        {
            return;
        }

        loggerFactory
            .CreateLogger(LoggerCategory)
            .LogWarning(
                "Registered {UserId} but could not grant the '{Role}' role: {Outcome}. The " +
                "account works, because ordinary access does not depend on the role, but it " +
                "will need granting before anything reads it. Roles are seeded by P1-16.",
                userId,
                KvittonRoles.User,
                roleResult.Outcome);
    }

    private static IResult ValidationFailed(Dictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(
            errors: errors.Where(entry => entry.Value.Length > 0).ToDictionary(),
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = "validation.failed",
            });
}
