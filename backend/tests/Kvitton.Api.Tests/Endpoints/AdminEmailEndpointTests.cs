using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminEmailEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_sends_a_test_email_to_their_own_address()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync("/api/admin/email/test");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.True(body.GetProperty("sent").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("failureReason").ValueKind);

        var sent = Assert.Single(api.EmailSender.Sent);
        Assert.Equal(AdminEmail, sent.To);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.email.test_sent", entry.Action);
        Assert.Equal("Email", entry.TargetType);
        Assert.Equal(AdminEmail, entry.TargetId);
        Assert.Equal(AdminEmail, entry.ActorEmail);
        Assert.Equal(AuthApiHarness.CallerAddress, entry.IpAddress);

        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_broken_transport_answers_200_with_sent_false_and_still_writes_the_audit_row()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        api.EmailSender.ThrowOn = new InvalidOperationException("connection refused");

        using var response = await api.PostAsync("/api/admin/email/test");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.False(body.GetProperty("sent").GetBoolean());
        Assert.Equal("connection refused", body.GetProperty("failureReason").GetString());

        Assert.Empty(api.EmailSender.Sent);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Contains("failed", entry.Detail, StringComparison.Ordinal);

        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_and_nothing_is_sent()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.PostAsync("/api/admin/email/test");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(api.EmailSender.Sent);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/admin/email/test");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(api.EmailSender.Sent);
    }

    private static async Task<AuthApiHarness> SignedInAsync(string role)
    {
        var api = await AuthApiHarness.StartAsync();

        var email = role == KvittonRoles.Admin ? AdminEmail : UserEmail;

        api.Accounts.Add(email, Password, emailVerified: true, role);

        (await api.LoginAsync(email, Password)).Dispose();

        return api;
    }
}
