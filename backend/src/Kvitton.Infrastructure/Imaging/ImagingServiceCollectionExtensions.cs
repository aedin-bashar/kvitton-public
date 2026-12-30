using ImageMagick;
using Kvitton.Application.Receipts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Imaging;

public static class ImagingServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonImaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<ReceiptUploadOptions>()
            .Bind(configuration.GetSection(ReceiptUploadOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var limits = new ReceiptUploadOptions();
        configuration.GetSection(ReceiptUploadOptions.SectionName).Bind(limits);

        ApplyResourceLimits(limits);

        services.AddSingleton<IReceiptImageProcessor, MagickReceiptImageProcessor>();

        services.AddSingleton<IReceiptUploadLimits>(provider =>
            provider.GetRequiredService<IOptions<ReceiptUploadOptions>>().Value);

        return services;
    }

    internal static void ApplyResourceLimits(ReceiptUploadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var ceiling = (ulong)Math.Max(1, options.MaxImagePixels);

        ResourceLimits.Width = ceiling;
        ResourceLimits.Height = ceiling;
    }
}
