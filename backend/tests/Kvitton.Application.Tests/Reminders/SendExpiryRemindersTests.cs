using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Reminders;
using Kvitton.Application.Tests.Warranties;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Reminders;

public class SendExpiryRemindersTests
{
    private static readonly DateOnly Today = new(2026, 6, 1);
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 6, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ann = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000001");
    private static readonly Guid Bo = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000002");

    private static WarrantyTracking DueWarrantyFor(Guid user, string product = "Kaffebryggare") =>
        WarrantyTracking.Create(
            WarrantyTrackingId.New(), user, ReceiptId.New(), null,
            product, 12, new DateOnly(2025, 6, 10), null);

    [Fact]
    public async Task A_user_with_a_warranty_and_a_return_window_gets_one_digest_with_both()
    {
        var world = new World();
        var warranty = DueWarrantyFor(Ann);
        world.Warranties.Warranties.Add(warranty);
        world.ReadModel.Warranties.Add(new DueWarranty(warranty.Id, Ann, "Kaffebryggare", warranty.ExpiresOn));
        world.ReadModel.ReturnWindows.Add(
            new ClosingReturnWindow(ReceiptId.New(), Ann, "ICA Maxi", new DateOnly(2026, 6, 5)));

        var result = await world.SendAsync();

        Assert.True(result.IsSuccess);
        var digest = Assert.Single(world.Notifier.Digests);
        Assert.Equal(Ann, digest.UserId);
        Assert.Equal(Today, digest.Today);
        Assert.Single(digest.Warranties);
        Assert.Single(digest.ReturnWindows);
        Assert.Equal(new ExpiryRemindersSent(1, 1, 1), result.Value);
    }

    [Fact]
    public async Task Each_user_gets_their_own_digest()
    {
        var world = new World();
        var annWarranty = DueWarrantyFor(Ann);
        var boWarranty = DueWarrantyFor(Bo, "Dammsugare");
        world.Warranties.Warranties.AddRange([annWarranty, boWarranty]);
        world.ReadModel.Warranties.Add(new DueWarranty(annWarranty.Id, Ann, "Kaffebryggare", annWarranty.ExpiresOn));
        world.ReadModel.Warranties.Add(new DueWarranty(boWarranty.Id, Bo, "Dammsugare", boWarranty.ExpiresOn));

        var result = await world.SendAsync();

        Assert.Equal(2, world.Notifier.Digests.Count);
        Assert.All(world.Notifier.Digests, d => Assert.Single(d.Warranties));
        Assert.DoesNotContain(
            world.Notifier.Digests,
            d => d.Warranties.Any(w => w.UserId != d.UserId));
        Assert.Equal(new ExpiryRemindersSent(2, 2, 0), result.Value);
    }

    [Fact]
    public async Task A_warranty_is_stamped_only_after_its_email_is_sent()
    {
        var world = new World();
        var warranty = DueWarrantyFor(Ann);
        world.Warranties.Warranties.Add(warranty);
        world.ReadModel.Warranties.Add(new DueWarranty(warranty.Id, Ann, "Kaffebryggare", warranty.ExpiresOn));

        await world.SendAsync();

        Assert.Equal(Now, warranty.ReminderSentAtUtc);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_user_with_no_address_leaves_the_warranty_unstamped()
    {
        var world = new World();
        world.Notifier.WithoutAddress.Add(Ann);
        var warranty = DueWarrantyFor(Ann);
        world.Warranties.Warranties.Add(warranty);
        world.ReadModel.Warranties.Add(new DueWarranty(warranty.Id, Ann, "Kaffebryggare", warranty.ExpiresOn));

        var result = await world.SendAsync();

        Assert.Null(warranty.ReminderSentAtUtc);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Equal(new ExpiryRemindersSent(0, 0, 0), result.Value);
    }

    [Fact]
    public async Task A_closing_return_window_is_emailed_but_never_stamped_or_saved()
    {
        var world = new World();
        world.ReadModel.ReturnWindows.Add(
            new ClosingReturnWindow(ReceiptId.New(), Ann, "Clas Ohlson", new DateOnly(2026, 6, 3)));

        var result = await world.SendAsync();

        Assert.Single(world.Notifier.Digests);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Equal(new ExpiryRemindersSent(1, 0, 1), result.Value);
    }

    [Fact]
    public async Task An_empty_morning_sends_nothing_and_commits_nothing()
    {
        var world = new World();

        var result = await world.SendAsync();

        Assert.Empty(world.Notifier.Digests);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Equal(new ExpiryRemindersSent(0, 0, 0), result.Value);
    }

    [Fact]
    public async Task The_read_is_made_with_the_requested_day_and_the_domain_lead_times()
    {
        var world = new World();

        await world.SendAsync(new SendExpiryReminders(new DateOnly(2027, 3, 9)));

        Assert.Equal(
            (new DateOnly(2027, 3, 9), WarrantyTracking.ReminderLeadDays, Receipt.ReturnReminderLeadDays),
            world.ReadModel.LastRead);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IExpiryReminderReadModel>(ReadModel);
            services.AddSingleton<IExpiryReminderNotifier>(Notifier);
            services.AddSingleton<IWarrantyRepository>(Warranties);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeExpiryReminderReadModel ReadModel { get; } = new();

        public FakeExpiryReminderNotifier Notifier { get; } = new();

        public FakeWarrantyRepository Warranties { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<ExpiryRemindersSent>> SendAsync(
            SendExpiryReminders? command = null,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command ?? new SendExpiryReminders(Today), cancellationToken);
    }

    private sealed class FakeExpiryReminderReadModel : IExpiryReminderReadModel
    {
        public List<DueWarranty> Warranties { get; } = [];

        public List<ClosingReturnWindow> ReturnWindows { get; } = [];

        public (DateOnly Today, int WarrantyLead, int ReturnLead)? LastRead { get; private set; }

        public Task<ExpiryReminderCandidates> ReadDueAsync(
            DateOnly today,
            int warrantyLeadDays,
            int returnLeadDays,
            CancellationToken cancellationToken = default)
        {
            LastRead = (today, warrantyLeadDays, returnLeadDays);

            return Task.FromResult(new ExpiryReminderCandidates(Warranties, ReturnWindows));
        }
    }

    private sealed class FakeExpiryReminderNotifier : IExpiryReminderNotifier
    {
        public List<ExpiryReminderDigest> Digests { get; } = [];

        public HashSet<Guid> WithoutAddress { get; } = [];

        public Task<bool> NotifyAsync(
            ExpiryReminderDigest digest,
            CancellationToken cancellationToken = default)
        {
            Digests.Add(digest);

            return Task.FromResult(!WithoutAddress.Contains(digest.UserId));
        }
    }
}
