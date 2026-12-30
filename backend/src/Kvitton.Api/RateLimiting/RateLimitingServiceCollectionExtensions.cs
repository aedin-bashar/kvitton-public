using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Kvitton.Api.RateLimiting;

public static class RateLimitingServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var settings = configuration
            .GetSection(RateLimitingOptions.SectionName)
            .Get<RateLimitingOptions>() ?? new RateLimitingOptions();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = OnRejectedAsync;

            options.AddPolicy(
                KvittonRateLimitPolicies.Auth,
                context => Window(
                    context,
                    KvittonRateLimitPolicies.Auth,
                    settings.Enabled,
                    settings.AuthPermitPerMinute,
                    TimeSpan.FromMinutes(1),
                    ClientKey));

            options.AddPolicy(
                KvittonRateLimitPolicies.AuthEmail,
                context => Window(
                    context,
                    KvittonRateLimitPolicies.AuthEmail,
                    settings.Enabled,
                    settings.EmailPermitPerHour,
                    TimeSpan.FromHours(1),
                    ClientKey));

            options.AddPolicy(
                KvittonRateLimitPolicies.Upload,
                context => Window(
                    context,
                    KvittonRateLimitPolicies.Upload,
                    settings.Enabled,
                    settings.UploadPermitPerHour,
                    TimeSpan.FromHours(1),
                    UserKey));

            options.AddPolicy(
                KvittonRateLimitPolicies.Export,
                context => Window(
                    context,
                    KvittonRateLimitPolicies.Export,
                    settings.Enabled,
                    settings.ExportPermitPerHour,
                    TimeSpan.FromHours(1),
                    UserKey));
        });

        return services;
    }

    private static RateLimitPartition<string> Window(
        HttpContext context,
        string policyName,
        bool enabled,
        int permitLimit,
        TimeSpan window,
        Func<HttpContext, string> partitionKey)
    {
        if (!enabled)
        {
            return RateLimitPartition.GetNoLimiter($"{policyName}:disabled");
        }

        return RateLimitPartition.GetFixedWindowLimiter(
            $"{policyName}:{partitionKey(context)}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true,
            });
    }

    private static string ClientKey(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;

        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.ToString();
    }

    private static string UserKey(HttpContext context)
    {
        var subject =
            context.User.FindFirstValue("sub")
            ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        return string.IsNullOrEmpty(subject)
            ? $"anon:{ClientKey(context)}"
            : $"user:{subject}";
    }

    private static ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var extensions = new Dictionary<string, object?>
        {
            ["errorCode"] = "rate_limit.exceeded",
        };

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            var seconds = (int)Math.Ceiling(retryAfter.TotalSeconds);

            context.HttpContext.Response.Headers.RetryAfter =
                seconds.ToString(CultureInfo.InvariantCulture);

            extensions["retryAfterSeconds"] = seconds;
        }

        return new ValueTask(Results.Problem(
                title: "Too many requests",
                detail: "Too many requests from this address. Wait a moment and try again.",
                statusCode: StatusCodes.Status429TooManyRequests,
                extensions: extensions)
            .ExecuteAsync(context.HttpContext));
    }
}
