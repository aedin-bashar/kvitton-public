using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Tests.Budgets;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class UpdateAdminSettingsTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_settings_are_staged_the_audit_row_is_written_and_both_are_saved_together()
    {
        var world = new World();

        var result = await world.UpdateAsync(new UpdateAdminSettings(
            Admin,
            "chefen@kvitton.test",
            "203.0.113.1",
            SignupOpen: false,
            DefaultUserMonthlyPages: 10,
            MaintenanceBannerText: "Underhåll pågår."));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.SignupOpen);
        Assert.Equal(10, result.Value.DefaultUserMonthlyPages);
        Assert.Equal("Underhåll pågår.", result.Value.MaintenanceBannerText);

        Assert.Equal(1, world.UnitOfWork.Saves);

        var staged = Assert.Single(world.Store.Staged);
        Assert.Equal(Admin, staged.UpdatedByUserId);
        Assert.Equal(Now, staged.UpdatedAtUtc);
        Assert.False(staged.Settings.SignupOpen);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.settings.updated", entry.Action);
        Assert.Equal("AppSetting", entry.TargetType);
        Assert.Equal("global", entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Equal("chefen@kvitton.test", entry.ActorEmail);
        Assert.Equal("203.0.113.1", entry.IpAddress);
        Assert.Equal(Now, entry.OccurredAtUtc);
        Assert.Contains("closed", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_banner_is_stored_as_empty_not_left_alone()
    {
        var world = new World();

        world.Store.Settings = new AdminSettings(true, 25, "Old banner.");

        var result = await world.UpdateAsync(new UpdateAdminSettings(
            Admin, "chefen@kvitton.test", null, true, 25, MaintenanceBannerText: null));

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.MaintenanceBannerText);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Contains("no maintenance banner", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_signup_flag_is_refused_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.UpdateAsync(new UpdateAdminSettings(
            Admin, "chefen@kvitton.test", null, SignupOpen: null, DefaultUserMonthlyPages: 25, MaintenanceBannerText: null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
        Assert.Empty(world.Store.Staged);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(501)]
    public async Task A_default_cap_outside_the_free_tier_is_refused(int pages)
    {
        var world = new World();

        var result = await world.UpdateAsync(new UpdateAdminSettings(
            Admin, "chefen@kvitton.test", null, true, pages, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_banner_longer_than_the_limit_is_refused()
    {
        var world = new World();

        var tooLong = new string('x', 501);

        var result = await world.UpdateAsync(new UpdateAdminSettings(
            Admin, "chefen@kvitton.test", null, true, 25, tooLong));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminSettingsStore>(Store);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminSettingsStore Store { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<AdminSettings>> UpdateAsync(
            UpdateAdminSettings command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
