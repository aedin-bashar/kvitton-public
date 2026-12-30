using FluentValidation;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class HistoryPeriodValidationTests
{
    [Fact]
    public void Historical_reads_require_two_ordered_dates_or_neither()
    {
        var services = new ServiceCollection();
        services.AddKvittonApplication();
        using var provider = services.BuildServiceProvider();
        var owner = Guid.NewGuid();
        Check(provider, (from, to) => new GetPlacesInsights(owner, from, to));
        Check(provider, (from, to) => new GetTrips(owner, from, to));
        Check(provider, (from, to) => new GetMerchantSpending(owner, MerchantId.New(), from, to));
        Check(provider, (from, to) => new GetItemPriceHistory(owner, "milk", null, from, to));
    }

    private static void Check<T>(ServiceProvider provider, Func<DateOnly?, DateOnly?, T> request)
    {
        var validator = provider.GetRequiredService<IValidator<T>>();
        var start = new DateOnly(2026, 7, 1);
        var end = new DateOnly(2026, 7, 31);
        Assert.True(validator.Validate(request(null, null)).IsValid);
        Assert.True(validator.Validate(request(start, end)).IsValid);
        Assert.True(validator.Validate(request(start, start)).IsValid);
        Assert.False(validator.Validate(request(start, null)).IsValid);
        Assert.False(validator.Validate(request(null, end)).IsValid);
        Assert.False(validator.Validate(request(end, start)).IsValid);
    }
}
