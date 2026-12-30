using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Api.Tests.Hosting;

public class ApplicationLayerCompositionTests
{
    [Fact]
    public async Task The_composed_api_can_resolve_the_dispatcher()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        using var scope = harness.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDispatcher>());
    }
}
