using Kvitton.Application.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Time;

public static class TimeServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonTime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();

        return services;
    }
}
