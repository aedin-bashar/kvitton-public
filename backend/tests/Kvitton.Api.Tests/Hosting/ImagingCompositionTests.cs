using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Api.Tests.Hosting;

public class ImagingCompositionTests
{
    [Fact]
    public async Task The_composed_api_can_resolve_the_image_processor()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        using var scope = harness.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IReceiptImageProcessor>());
    }
}
