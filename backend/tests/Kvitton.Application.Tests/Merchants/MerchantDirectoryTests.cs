using Kvitton.Application.Merchants;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Merchants;

public class MerchantDirectoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 25, 11, 16, 0, TimeSpan.Zero);

    private static readonly ExtractedMerchantAddress MalmoAddress = new(
        "Katrinelundsvägen 5",
        "212 45",
        "Malmö",
        "SWE",
        0.949m);

    [Fact]
    public async Task A_shop_nobody_has_seen_is_entered_into_the_directory()
    {
        var world = new World();

        var merchant = await world.ResolveAsync("WILLY:S");

        Assert.Equal("WILLY:S", merchant.CanonicalName);
        Assert.Equal("willy s", merchant.NormalisedKey);
        Assert.Equal(Now, merchant.CreatedAtUtc);
        Assert.Same(merchant, Assert.Single(world.Merchants.Added));
    }

    [Fact]
    public async Task A_shop_that_is_already_there_is_answered_rather_than_created()
    {
        var world = new World();
        var existing = world.Merchants.Existing("WILLY:S", Now.AddDays(-30));

        var merchant = await world.ResolveAsync("WILLY:S");

        Assert.Same(existing, merchant);
        Assert.Single(world.Merchants.Added);
    }

    [Theory]
    [InlineData("WILLY:S")]
    [InlineData("Willy:s")]
    [InlineData("willy:s")]
    [InlineData("  WILLY:S  ")]
    public async Task Every_spelling_of_one_shop_resolves_onto_one_row(string spelling)
    {
        var world = new World();
        var existing = world.Merchants.Existing("WILLY:S", Now.AddDays(-30));

        Assert.Same(existing, await world.ResolveAsync(spelling));
    }

    [Fact]
    public async Task The_lookup_is_by_key_and_the_key_alone()
    {
        var world = new World();

        await world.ResolveAsync("WILLY:S");

        Assert.Equal("willy s", Assert.Single(world.Merchants.LookedUp));
    }

    [Fact]
    public async Task The_row_keeps_the_spelling_it_was_created_with()
    {
        var world = new World();
        world.Merchants.Existing("WILLY:S", Now.AddDays(-30));

        var merchant = await world.ResolveAsync("willy:s");

        Assert.Equal("WILLY:S", merchant.CanonicalName);
    }

    [Fact]
    public async Task The_shop_that_drops_its_punctuation_is_a_second_row_and_that_is_known()
    {
        var world = new World();
        var sign = await world.ResolveAsync("WILLY:S");

        var typed = await world.ResolveAsync("Willys");

        Assert.NotEqual(sign.Id, typed.Id);
    }

    [Fact]
    public async Task Two_different_shops_are_two_rows()
    {
        var world = new World();

        var willys = await world.ResolveAsync("WILLY:S");
        var ica = await world.ResolveAsync("ICA Maxi");

        Assert.NotEqual(willys.Id, ica.Id);
        Assert.Equal(2, world.Merchants.Added.Count);
    }

    [Fact]
    public async Task A_name_is_required()
    {
        var world = new World();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => world.Directory.ResolveAsync(null!, null, Now));
    }

    [Fact]
    public async Task The_token_reaches_the_lookup()
    {
        using var cancellation = new CancellationTokenSource();
        var world = new World();

        await world.Directory.ResolveAsync(
            MerchantName.From("WILLY:S"),
            null,
            Now,
            cancellation.Token);

        Assert.Equal(cancellation.Token, world.Merchants.LastToken);
    }

    [Fact]
    public async Task A_new_shop_is_described_by_the_receipt_that_found_it()
    {
        var world = new World();

        var merchant = await world.ResolveAsync("WILLY:S", MalmoAddress);

        Assert.Equal("Katrinelundsvägen 5", merchant.Address);
        Assert.Equal("212 45", merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
    }

    [Fact]
    public async Task The_three_letter_country_a_provider_answers_with_becomes_two()
    {
        var world = new World();

        var merchant = await world.ResolveAsync("WILLY:S", MalmoAddress);

        Assert.Equal("SE", merchant.Country!.Value);
    }

    [Fact]
    public async Task A_country_nothing_recognises_leaves_the_column_empty()
    {
        var world = new World();

        var merchant = await world.ResolveAsync(
            "WILLY:S",
            MalmoAddress with { CountryCode = "SVER" });

        Assert.Null(merchant.Country);
        Assert.Equal("Malmö", merchant.City);
    }

    [Fact]
    public async Task A_reading_with_no_address_leaves_the_row_as_it_was()
    {
        var world = new World();
        var existing = world.Merchants.Existing("WILLY:S", Now.AddDays(-30));
        existing.DescribeAddress("Katrinelundsvägen 5", "212 45", "Malmö", CountryCode.From("SE"));

        var merchant = await world.ResolveAsync("WILLY:S");

        Assert.Equal("Katrinelundsvägen 5", merchant.Address);
    }

    [Fact]
    public async Task A_second_receipt_does_not_move_a_shop_that_is_already_described()
    {
        var world = new World();
        var existing = world.Merchants.Existing("ICA Maxi", Now.AddDays(-30));
        existing.DescribeAddress("Storgatan 1", "111 22", "Malmö", CountryCode.From("SE"));

        var merchant = await world.ResolveAsync(
            "ICA Maxi",
            new ExtractedMerchantAddress("Kungsgatan 9", "903 21", "Umeå", "NOR", 0.9m));

        Assert.Equal("Storgatan 1", merchant.Address);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IMerchantRepository>(Merchants);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeMerchantRepository Merchants { get; } = new();

        public IMerchantDirectory Directory =>
            _provider.CreateScope().ServiceProvider.GetRequiredService<IMerchantDirectory>();

        public Task<Merchant> ResolveAsync(string name, ExtractedMerchantAddress? address = null) =>
            Directory.ResolveAsync(MerchantName.From(name), address, Now);
    }
}
