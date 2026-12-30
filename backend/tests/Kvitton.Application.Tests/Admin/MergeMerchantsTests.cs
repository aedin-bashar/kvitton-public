using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class MergeMerchantsTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-00000000000a");
    private static readonly DateTimeOffset Now = new(2026, 9, 21, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_survivor_is_admin_merchant_not_found_and_nothing_is_merged()
    {
        var world = new World();

        var duplicate = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys AB"), Now));

        var result = await world.MergeAsync(new MergeMerchants(
            Admin, "chefen@kvitton.test", "203.0.113.9", MerchantId.New(), duplicate.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.MerchantNotFound, result.Error);
        Assert.Empty(world.Merchants.Merges);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task An_unknown_duplicate_is_admin_merchant_not_found()
    {
        var world = new World();

        var survivor = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys"), Now));

        var result = await world.MergeAsync(new MergeMerchants(
            Admin, "chefen@kvitton.test", "203.0.113.9", survivor.Id, MerchantId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.MerchantNotFound, result.Error);
        Assert.Empty(world.Merchants.Merges);
    }

    [Fact]
    public async Task Merging_a_shop_into_itself_is_refused()
    {
        var world = new World();

        var shop = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys"), Now));

        var result = await world.MergeAsync(new MergeMerchants(
            Admin, "chefen@kvitton.test", "203.0.113.9", shop.Id, shop.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Merchants.Merges);
    }

    [Fact]
    public async Task A_merge_runs_the_re_point_audits_the_action_and_answers_with_the_counts()
    {
        var world = new World();
        world.Merchants.MergeResult = new MerchantMergeCounts(ReceiptsRepointed: 7, RulesRepointed: 2);

        var survivor = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys"), Now));
        var duplicate = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys AB"), Now));

        var result = await world.MergeAsync(new MergeMerchants(
            Admin, "chefen@kvitton.test", "203.0.113.9", survivor.Id, duplicate.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(survivor.Id.Value, result.Value.SurvivorId);
        Assert.Equal(7, result.Value.ReceiptsRepointed);
        Assert.Equal(2, result.Value.RulesRepointed);

        var merge = Assert.Single(world.Merchants.Merges);
        Assert.Equal((survivor.Id.Value, duplicate.Id.Value), merge);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.merchant.merged", entry.Action);
        Assert.Equal("Merchant", entry.TargetType);
        Assert.Equal(survivor.Id.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
    }

    [Fact]
    public async Task The_audit_row_is_staged_before_the_re_point_runs()
    {
        var world = new World();
        world.Merchants.ThrowOnMerge = true;

        var survivor = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys"), Now));
        var duplicate = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("Willys AB"), Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.MergeAsync(new MergeMerchants(
            Admin, "chefen@kvitton.test", "203.0.113.9", survivor.Id, duplicate.Id)));

        Assert.Single(world.AuditLog.Entries);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminMerchantStore>(Merchants);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminMerchantStore Merchants { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public Task<Result<MerchantMergeOutcome>> MergeAsync(
            MergeMerchants command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
