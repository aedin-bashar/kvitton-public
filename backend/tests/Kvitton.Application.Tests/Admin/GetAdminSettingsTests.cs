using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GetAdminSettingsTests
{
    [Fact]
    public async Task A_fresh_deployment_answers_with_the_shipped_fallback()
    {
        var world = new World();

        var settings = (await world.GetAsync()).Value;

        Assert.True(settings.SignupOpen);
        Assert.Equal(25, settings.DefaultUserMonthlyPages);
        Assert.Equal(string.Empty, settings.MaintenanceBannerText);
        Assert.Equal(1, world.Store.ReadCount);
    }

    [Fact]
    public async Task Whatever_the_store_answers_with_passes_through_unchanged()
    {
        var world = new World();

        world.Store.Settings = new AdminSettings(false, 10, "Underhåll pågår 22:00–23:00.");

        var settings = (await world.GetAsync()).Value;

        Assert.False(settings.SignupOpen);
        Assert.Equal(10, settings.DefaultUserMonthlyPages);
        Assert.Equal("Underhåll pågår 22:00–23:00.", settings.MaintenanceBannerText);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminSettingsStore>(Store);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminSettingsStore Store { get; } = new();

        public Task<Result<AdminSettings>> GetAsync(CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GetAdminSettings(), cancellationToken);
    }
}
