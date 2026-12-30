using ImageMagick;
using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Imaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Imaging;

public class ImagingRegistrationTests
{
    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(
                setting => $"ReceiptUpload:{setting.Key}",
                setting => setting.Value))
            .Build();

    private static ReceiptUploadOptions Bind(IConfiguration configuration) =>
        new ServiceCollection()
            .AddKvittonImaging(configuration)
            .BuildServiceProvider()
            .GetRequiredService<IOptions<ReceiptUploadOptions>>()
            .Value;

    [Fact]
    public void The_processor_resolves_and_is_shared()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddKvittonImaging(Configuration())
            .BuildServiceProvider();

        var processor = services.GetRequiredService<IReceiptImageProcessor>();

        Assert.IsType<MagickReceiptImageProcessor>(processor);
        Assert.Same(processor, services.GetRequiredService<IReceiptImageProcessor>());
    }

    [Fact]
    public void An_absent_section_leaves_the_defaults_in_place()
    {
        var options = Bind(Configuration());

        Assert.Equal(400, options.ThumbnailLongestEdge);
        Assert.Equal(60_000_000, options.MaxImagePixels);

        Assert.Equal(10 * 1024 * 1024, options.MaxUploadBytes);
        Assert.Equal(4 * 1024 * 1024, options.MaxStoredBytes);
    }

    [Fact]
    public void The_section_is_read()
    {
        var options = Bind(Configuration(
            ("ThumbnailLongestEdge", "320"),
            ("MaxImagePixels", "8000000"),
            ("MaxUploadBytes", "2097152"),
            ("MaxStoredBytes", "1048576")));

        Assert.Equal(320, options.ThumbnailLongestEdge);
        Assert.Equal(8_000_000, options.MaxImagePixels);
        Assert.Equal(2_097_152, options.MaxUploadBytes);
        Assert.Equal(1_048_576, options.MaxStoredBytes);
    }

    [Fact]
    public void The_application_layer_sees_the_same_bound_limits()
    {
        var services = new ServiceCollection()
            .AddKvittonImaging(Configuration(("MaxUploadBytes", "2097152")))
            .BuildServiceProvider();

        var limits = services.GetRequiredService<IReceiptUploadLimits>();

        Assert.Same(services.GetRequiredService<IOptions<ReceiptUploadOptions>>().Value, limits);
        Assert.Equal(2_097_152, limits.MaxUploadBytes);
    }

    [Theory]
    [InlineData("ThumbnailLongestEdge", "16")]
    [InlineData("ThumbnailLongestEdge", "4000")]
    [InlineData("MaxImagePixels", "500")]
    [InlineData("MaxImagePixels", "900000000")]
    [InlineData("MaxUploadBytes", "1024")]
    [InlineData("MaxUploadBytes", "999999999")]
    [InlineData("MaxStoredBytes", "1024")]
    [InlineData("MaxStoredBytes", "999999999")]
    public void A_limit_outside_its_range_fails_validation(string key, string value)
    {
        Assert.Throws<OptionsValidationException>(() => Bind(Configuration((key, value))));
    }

    [Fact]
    public void Registering_bounds_what_the_decoder_will_accept()
    {
        new ServiceCollection().AddKvittonImaging(Configuration(("MaxImagePixels", "12000000")));

        Assert.Equal(12_000_000UL, ResourceLimits.Width);
        Assert.Equal(12_000_000UL, ResourceLimits.Height);
    }
}
