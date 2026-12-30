using Kvitton.Api.Endpoints;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvitton.Api.Tests.Endpoints;

public class RegisterEndpointTests
{
    private static readonly Guid NewUserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private static Task<IResult> RegisterAsync(
        RegisterRequest request,
        StubIdentityService identity,
        StubEmailVerificationSender? verificationSender = null,
        StubAdminSettingsStore? adminSettings = null) =>
        AuthEndpoints.RegisterAsync(
            request,
            identity,
            adminSettings ?? new StubAdminSettingsStore(),
            verificationSender ?? new StubEmailVerificationSender(),
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static string? ErrorCodeOf(object? problemDetails) =>
        problemDetails switch
        {
            Microsoft.AspNetCore.Mvc.ProblemDetails details =>
                details.Extensions.TryGetValue("errorCode", out var code) ? code as string : null,
            _ => null,
        };

    [Fact]
    public async Task A_new_account_is_created_and_granted_the_user_role()
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = RegistrationResult.Success(NewUserId),
        };

        var result = await RegisterAsync(new RegisterRequest("someone@example.com", "Password12"), identity);

        var created = Assert.IsType<Created<RegisterResponse>>(result);

        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal(NewUserId, created.Value!.UserId);
        Assert.Equal("someone@example.com", created.Value.Email);

        Assert.Equal([KvittonRoles.User], identity.GrantedRoles);
    }

    [Fact]
    public async Task The_email_is_trimmed_before_registration()
    {
        var identity = new StubIdentityService();

        await RegisterAsync(new RegisterRequest("  someone@example.com  ", "Password12"), identity);

        Assert.Equal(["someone@example.com"], identity.RegisteredEmails);
    }

    [Fact]
    public async Task A_taken_address_is_a_conflict_with_the_spec_error_code()
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = RegistrationResult.EmailAlreadyRegistered(),
        };

        var result = await RegisterAsync(new RegisterRequest("taken@example.com", "Password12"), identity);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal("auth.email_already_registered", ErrorCodeOf(problem.ProblemDetails));

        Assert.Empty(identity.GrantedRoles);
    }

    [Fact]
    public async Task A_rejected_password_is_a_validation_problem_carrying_the_reasons()
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = RegistrationResult.Rejected(["Passwords must be at least 10 characters."]),
        };

        var result = await RegisterAsync(new RegisterRequest("someone@example.com", "short"), identity);

        var problem = Assert.IsType<ValidationProblem>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("validation.failed", ErrorCodeOf(problem.ProblemDetails));
        Assert.Contains(
            "Passwords must be at least 10 characters.",
            problem.ProblemDetails.Errors["password"]);
    }

    [Theory]
    [InlineData("", "Password12")]
    [InlineData("   ", "Password12")]
    [InlineData("someone@example.com", "")]
    [InlineData("someone@example.com", "   ")]
    public async Task A_missing_field_is_rejected_before_identity_is_called(string email, string password)
    {
        var identity = new StubIdentityService();

        var result = await RegisterAsync(new RegisterRequest(email, password), identity);

        var problem = Assert.IsType<ValidationProblem>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("validation.failed", ErrorCodeOf(problem.ProblemDetails));

        Assert.Empty(identity.RegisteredEmails);
    }

    [Fact]
    public async Task Signup_closed_is_forbidden_and_identity_is_never_asked()
    {
        var identity = new StubIdentityService();
        var adminSettings = new StubAdminSettingsStore
        {
            Settings = new AdminSettings(SignupOpen: false, DefaultUserMonthlyPages: 25, MaintenanceBannerText: string.Empty),
        };

        var result = await RegisterAsync(
            new RegisterRequest("someone@example.com", "Password12"),
            identity,
            adminSettings: adminSettings);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
        Assert.Equal("auth.signup_closed", ErrorCodeOf(problem.ProblemDetails));
        Assert.Empty(identity.RegisteredEmails);
    }

    [Fact]
    public async Task A_new_account_is_sent_a_verification_email()
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = RegistrationResult.Success(NewUserId),
        };

        var verificationSender = new StubEmailVerificationSender();

        await RegisterAsync(
            new RegisterRequest("  someone@example.com  ", "Password12"),
            identity,
            verificationSender);

        Assert.Equal(["someone@example.com"], verificationSender.SentTo);
    }

    [Fact]
    public async Task A_mail_server_that_is_down_does_not_fail_the_registration()
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = RegistrationResult.Success(NewUserId),
        };

        var verificationSender = new StubEmailVerificationSender
        {
            Throws = new InvalidOperationException("The SMTP host refused the connection."),
        };

        var result = await RegisterAsync(
            new RegisterRequest("someone@example.com", "Password12"),
            identity,
            verificationSender);

        var created = Assert.IsType<Created<RegisterResponse>>(result);

        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal(["someone@example.com"], verificationSender.SentTo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nothing_is_sent_when_no_account_was_created(bool addressWasTaken)
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = addressWasTaken
                ? RegistrationResult.EmailAlreadyRegistered()
                : RegistrationResult.Rejected(["Passwords must be at least 10 characters."]),
        };

        var verificationSender = new StubEmailVerificationSender();

        await RegisterAsync(
            new RegisterRequest("taken@example.com", "short"),
            identity,
            verificationSender);

        Assert.Empty(verificationSender.SentTo);
    }

    [Fact]
    public async Task A_failed_role_grant_does_not_fail_the_registration()
    {
        var identity = new StubIdentityService
        {
            RegistrationResult = RegistrationResult.Success(NewUserId),
            RoleChangeResult = RoleChangeResult.RoleNotFound(),
        };

        var result = await RegisterAsync(new RegisterRequest("someone@example.com", "Password12"), identity);

        var created = Assert.IsType<Created<RegisterResponse>>(result);

        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal([KvittonRoles.User], identity.GrantedRoles);
    }
}
