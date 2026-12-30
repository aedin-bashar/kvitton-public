using Kvitton.Application.Geocoding;

namespace Kvitton.Application.Tests.Geocoding;

public class ShopMatchTests
{
    // Four branches in one town, as a map could list them.
    private static readonly ShopCandidate[] Maxi =
    [
        new("Maxi ICA Stormarknad Toftanäs", "Topplocksgatan", "212 41", "Malmö"),
        new("ICA Maxi Ängsvägen", "Exempelgatan", "211 00", "Malmö"),
        new("Maxi ICA Stormarknad", "Lundavägen", "232 37", "Malmö"),
        new("Maxi ICA Stormarknad Västra Hamnen", "Masttorget", "211 77", "Malmö"),
    ];

    [Theory]
    [InlineData("ICA Maxi Malmö Angsvagen", 1)]
    [InlineData("ICA MAXI ÄNGSVÄGEN MALMO", 1)]
    [InlineData("ICA Maxi Malmö Toftanas", 0)]
    [InlineData("ICA Maxi Stormarknad Malmö Västra Hamnen", 3)]
    [InlineData("ICA Maxi Malmö Lundavägen", 2)]
    public void The_branch_on_the_receipt_is_singled_out(string receipt, int expected) =>
        Assert.Equal((expected, false), ShopMatch.Find(receipt, null, null, Maxi));

    [Fact]
    public void A_receipt_without_a_branch_is_uncertain_even_if_one_shop_has_the_plain_name() =>
        Assert.Equal((null, true), ShopMatch.Find("ICA Maxi Malmö", null, null, Maxi));

    [Theory]
    [InlineData("ICA Maxi Lund Angsvagen")]
    [InlineData("ICA Maxi Angsvagen")]
    [InlineData("ICA Maxi Malmö Jägersro")]
    [InlineData("Willys Malmö Angsvagen")]
    public void Another_town_branch_or_chain_is_not_accepted(string receipt) =>
        Assert.Equal((null, false), ShopMatch.Find(receipt, null, null, Maxi));

    [Fact]
    public void A_shop_of_a_sister_chain_is_not_accepted() =>
        Assert.Equal(
            (null, true),
            ShopMatch.Find("Willys Lund", null, null, [new("Willys Hemma", "Testgatan", "222 22", "Lund")]));

    [Theory]
    [InlineData("21100", true)]
    [InlineData("211 11", false)]
    public void A_postal_code_that_was_read_must_agree(string postalCode, bool accepted) =>
        Assert.Equal(
            (accepted ? 1 : null, false),
            ShopMatch.Find("ICA Maxi Ängsvägen", postalCode, "MALMÖ", Maxi));

    [Fact]
    public void The_second_search_leaves_out_the_last_word()
    {
        Assert.Equal(
            ["ICA Maxi Malmö Angsvagen", "ICA Maxi Malmö"],
            ShopMatch.Searches("ICA Maxi Malmö Angsvagen", null));
        Assert.Equal(["Willys Malmö"], ShopMatch.Searches("Willys", "Malmö"));
        Assert.Equal(["Willys Malmö"], ShopMatch.Searches("Willys Malmö", "MALMÖ"));
    }
}
