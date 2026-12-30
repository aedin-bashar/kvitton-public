using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Privacy;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Privacy;

public class EraseMyAccountTests
{
    private static readonly Guid Owner = Guid.Parse("e1e1e1e1-0000-4000-8000-000000000001");

    [Fact]
    public async Task A_completed_erasure_reports_the_counts_for_the_audit_line()
    {
        var world = new World
        {
            Eraser = { Outcome = new AccountErasureOutcome("owner@example.com", 4, 3) },
        };

        var result = await world.EraseAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("owner@example.com", result.Value.Email);
        Assert.Equal(4, result.Value.ReceiptsErased);
        Assert.Equal(3, result.Value.ImagesErased);
    }

    [Fact]
    public async Task The_erasure_is_asked_for_the_requests_user_id()
    {
        var world = new World();

        await world.EraseAsync();

        Assert.Equal(Owner, Assert.Single(world.Eraser.Erased));
    }

    [Fact]
    public async Task A_token_that_outlived_its_account_is_refused()
    {
        var world = new World { Eraser = { AccountGone = true } };

        var result = await world.EraseAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("auth.invalid_credentials", result.Error.Code);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new EraseMyAccount(Guid.Empty));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Eraser.Erased);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAccountEraser>(Eraser);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAccountEraser Eraser { get; } = new();

        public Task<Result<AccountErasureReport>> EraseAsync() =>
            SendAsync(new EraseMyAccount(Owner));

        public Task<Result<AccountErasureReport>> SendAsync(
            EraseMyAccount request,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken);
    }

    private sealed class FakeAccountEraser : IAccountEraser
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
}
