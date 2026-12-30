using System.Globalization;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class NormalisedItemNameTests
{
    [Fact]
    public void A_description_becomes_a_lower_case_key()
    {
        Assert.Equal("banan", NormalisedItemName.From("BANAN").Value);
    }

    [Theory]
    [InlineData("KAVLI MJUKOST RÄKOST", "kavli mjukost räkost")]
    [InlineData("  BANAN   KRAV  ", "banan krav")]
    [InlineData("USB-C KABEL", "usb c kabel")]
    [InlineData("COCA-COLA, ZERO", "coca cola zero")]
    [InlineData("KEX/CHOKLAD", "kex choklad")]
    public void Punctuation_and_padding_separate_words_and_are_then_gone(string raw, string expected)
    {
        Assert.Equal(expected, NormalisedItemName.From(raw).Value);
    }

    [Fact]
    public void Swedish_letters_are_letters()
    {
        Assert.NotEqual(
            NormalisedItemName.From("ÄGG").Value,
            NormalisedItemName.From("AGG").Value);
    }

    [Fact]
    public void The_key_is_the_same_in_every_culture()
    {
        var original = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Assert.Equal("filmjölk", NormalisedItemName.From("FILMJ").Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("ARLA MELLANMJÖLK 1,5L", "arla mellanmjölk")]
    [InlineData("ARLA MELLANMJÖLK 1.5 L", "arla mellanmjölk")]
    [InlineData("ARLA MELLANMJÖLK 1,5 L", "arla mellanmjölk")]
    [InlineData("HAVREGRYN 1KG", "havregryn")]
    [InlineData("YES DISKMEDEL 450ML", "yes diskmedel")]
    [InlineData("BROOKLYN LAGER 33CL", "brooklyn lager")]
    [InlineData("LAMBI TOAPAPPER 8P", "lambi toapapper")]
    [InlineData("BRYGGKAFFE 12 ST", "bryggkaffe")]
    [InlineData("USB-C KABEL 2M", "usb c kabel")]
    [InlineData("KEX CHOKLAD 2X100G", "kex choklad")]
    [InlineData("LÄSK 6-PACK", "läsk")]
    public void A_size_is_how_much_there_is_and_not_which_product_it_is(string raw, string expected)
    {
        Assert.Equal(expected, NormalisedItemName.From(raw).Value);
    }

    [Fact]
    public void The_same_product_written_two_ways_gets_one_key()
    {
        Assert.Equal(
            NormalisedItemName.From("ARLA MELLANMJÖLK 1,5L").Value,
            NormalisedItemName.From("Arla Mellanmjölk 1.5 l").Value);
    }

    [Theory]
    [InlineData("MILES BENSIN 95", "miles bensin 95")]
    [InlineData("RIOJA CRIANZA 2022", "rioja crianza 2022")]
    [InlineData("ANKER POWERCORE 10000", "anker powercore 10000")]
    public void A_number_with_no_unit_behind_it_stays(string raw, string expected)
    {
        Assert.Equal(expected, NormalisedItemName.From(raw).Value);
    }

    [Fact]
    public void Two_octane_ratings_are_two_products()
    {
        Assert.NotEqual(
            NormalisedItemName.From("MILES BENSIN 95").Value,
            NormalisedItemName.From("MILES BENSIN 98").Value);
    }

    [Fact]
    public void A_unit_standing_on_its_own_is_a_word()
    {
        Assert.Equal("cappuccino l", NormalisedItemName.From("CAPPUCCINO L").Value);
    }

    [Theory]
    [InlineData("BANAN EKO", "banan ekologisk")]
    [InlineData("MELLANMJ 1,5L", "mellanmjölk")]
    [InlineData("KYCKL LÅRFILÉ", "kyckling lårfilé")]
    [InlineData("SKIV OST", "skivad ost")]
    [InlineData("HUSHÅLLSP 4P", "hushållspapper")]
    public void A_truncation_is_expanded_to_the_word_it_is_short_for(string raw, string expected)
    {
        Assert.Equal(expected, NormalisedItemName.From(raw).Value);
    }

    [Fact]
    public void The_expansion_matches_whole_tokens_and_never_prefixes()
    {
        Assert.Equal("ekonomipack", NormalisedItemName.From("EKONOMIPACK").Value);
    }

    [Fact]
    public void Expanding_an_already_expanded_key_changes_nothing()
    {
        var once = NormalisedItemName.From("MELLANMJ").Value;

        Assert.Equal(once, NormalisedItemName.From(once).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("***")]
    [InlineData("500 G")]
    [InlineData("2 X 100 G")]
    public void A_description_with_nothing_groupable_in_it_has_no_key(string? raw)
    {
        Assert.False(NormalisedItemName.TryFrom(raw, out var name));
        Assert.Null(name);
    }

    [Fact]
    public void From_refuses_what_TryFrom_declines()
    {
        Assert.Throws<ArgumentException>(() => NormalisedItemName.From("500 G"));
    }

    [Fact]
    public void A_key_never_outgrows_its_column()
    {
        var raw = string.Join(' ', Enumerable.Repeat("EKO", 75));

        var value = NormalisedItemName.From(raw).Value;

        Assert.True(value.Length <= NormalisedItemName.MaxLength);

        Assert.EndsWith("ekologisk", value, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_keys_with_the_same_value_are_the_same_key()
    {
        Assert.Equal(NormalisedItemName.From("BANAN"), NormalisedItemName.From("Banan"));
    }
}
