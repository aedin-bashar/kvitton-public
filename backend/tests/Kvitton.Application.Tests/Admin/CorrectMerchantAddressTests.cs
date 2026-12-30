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

public class CorrectMerchantAddressTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000009");
    private static readonly DateTimeOffset Now = new(2026, 9, 20, 8, 15, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_merchant_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.CorrectAsync(Command(MerchantId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.MerchantNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_correction_overwrites_the_address_re_queues_geocoding_and_audits_the_action()
    {
        var world = new World();

        var shop = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), Now.AddYears(-1));
        shop.DescribeAddress("Storgatan 1", "111 22", "Malmö", CountryCode.From("SE"));
        shop.RecordGeocodeSuccess(55.6m, 13.0m, Now.AddYears(-1));
        world.Merchants.Seed(shop);

        var result = await world.CorrectAsync(new CorrectMerchantAddress(
            Admin, "chefen@kvitton.test", "203.0.113.7", shop.Id,
            Street: "Kungsgatan 9", PostalCode: "903 21", City: "Umeå", CountryCode: "SE"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Kungsgatan 9", shop.Address);
        Assert.Equal("Umeå", shop.City);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        Assert.Null(shop.Latitude);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.merchant.address_corrected", entry.Action);
        Assert.Equal("Merchant", entry.TargetType);
        Assert.Equal(shop.Id.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
    }

    [Fact]
    public async Task A_correction_that_names_only_a_country_is_refused()
    {
        var world = new World();

        var shop = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("ICA"), Now.AddYears(-1)));

        var result = await world.CorrectAsync(new CorrectMerchantAddress(
            Admin, "chefen@kvitton.test", "203.0.113.7", shop.Id,
            Street: null, PostalCode: null, City: null, CountryCode: "SE"));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task An_unrecognised_country_is_refused_rather_than_dropped()
    {
        var world = new World();

        var shop = world.Merchants.Seed(Merchant.FirstSeen(MerchantName.From("ICA"), Now.AddYears(-1)));

        var result = await world.CorrectAsync(new CorrectMerchantAddress(
            Admin, "chefen@kvitton.test", "203.0.113.7", shop.Id,
            Street: "Storgatan 1", PostalCode: null, City: "Umeå", CountryCode: "Sverige"));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static CorrectMerchantAddress Command(MerchantId id) => new(
        Admin, "chefen@kvitton.test", "203.0.113.7", id,
        Street: "Storgatan 1", PostalCode: "111 22", City: "Malmö", CountryCode: "SE");

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminMerchantStore>(Merchants);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminMerchantStore Merchants { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> CorrectAsync(
            CorrectMerchantAddress command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
