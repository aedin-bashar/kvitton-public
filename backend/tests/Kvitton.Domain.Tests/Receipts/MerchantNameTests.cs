using System.Globalization;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class MerchantNameTests
{
    [Fact]
    public void A_name_keeps_its_spelling_and_gains_a_key()
    {
        var name = MerchantName.From("ICA Maxi");

        Assert.Equal("ICA Maxi", name.Value);
        Assert.Equal("ica maxi", name.NormalisedKey);
    }

    [Theory]
    [InlineData("  ICA Maxi  ", "ICA Maxi")]
    [InlineData("ICA    Maxi", "ICA Maxi")]
    [InlineData("ICA\tMaxi\n", "ICA Maxi")]
    public void Whatever_whitespace_it_arrived_with_is_tidied(string raw, string expected)
    {
        Assert.Equal(expected, MerchantName.From(raw).Value);
    }

    [Theory]
    [InlineData("Kjell & Company", "kjell company")]
    [InlineData("Clas Ohlson AB", "clas ohlson ab")]
    [InlineData("7-Eleven", "7 eleven")]
    [InlineData("St1", "st1")]
    [InlineData("OKQ8", "okq8")]
    [InlineData("Apotek Hjärtat", "apotek hjärtat")]
    [InlineData("Systembolaget, Söder", "systembolaget söder")]
    [InlineData("...ICA...", "ica")]
    public void Punctuation_separates_words_and_is_then_gone(string raw, string expectedKey)
    {
        Assert.Equal(expectedKey, MerchantName.From(raw).NormalisedKey);
    }

    [Fact]
    public void Swedish_letters_are_letters()
    {
        Assert.NotEqual(
            MerchantName.From("Höganäs").NormalisedKey,
            MerchantName.From("Hoganas").NormalisedKey);
    }

    [Fact]
    public void The_key_is_the_same_in_every_culture()
    {
        var original = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Assert.Equal("ica maxi", MerchantName.From("ICA MAXI").NormalisedKey);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Two_spellings_of_one_shop_share_a_key_and_are_not_the_same_value()
    {
        var upper = MerchantName.From("ICA MAXI");
        var mixed = MerchantName.From("Ica Maxi");

        Assert.Equal(upper.NormalisedKey, mixed.NormalisedKey);
        Assert.NotEqual(upper, mixed);
    }

    [Fact]
    public void The_same_name_twice_is_the_same_value()
    {
        Assert.Equal(MerchantName.From("Willys"), MerchantName.From("Willys"));
        Assert.Equal(MerchantName.From("Willys").GetHashCode(), MerchantName.From("Willys").GetHashCode());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("***")]
    [InlineData(" - ")]
    public void Text_with_nothing_to_match_on_is_not_a_merchant(string? raw)
    {
        Assert.False(MerchantName.TryFrom(raw, out var name));
        Assert.Null(name);
    }

    [Fact]
    public void A_name_that_cannot_be_made_throws_when_a_person_typed_it()
    {
        var failure = Assert.Throws<ArgumentException>(() => MerchantName.From("***"));

        Assert.Equal("value", failure.ParamName);
    }

    [Fact]
    public void A_name_as_long_as_the_column_fits()
    {
        var longest = new string('a', MerchantName.MaxLength);

        Assert.Equal(longest, MerchantName.From(longest).Value);
    }

    [Fact]
    public void A_name_longer_than_the_column_does_not()
    {
        Assert.False(MerchantName.TryFrom(new string('a', MerchantName.MaxLength + 1), out _));
    }

    [Fact]
    public void The_limit_is_on_the_name_not_on_its_padding()
    {
        var padded = new string(' ', 60) + new string('a', MerchantName.MaxLength) + new string(' ', 60);

        var made = MerchantName.TryFrom(padded, out var name);

        Assert.True(made);
        Assert.NotNull(name);
        Assert.Equal(MerchantName.MaxLength, name.Value.Length);
    }

    [Fact]
    public void A_name_reads_as_itself()
    {
        Assert.Equal("Hemköp", MerchantName.From("Hemköp").ToString());
    }
}
