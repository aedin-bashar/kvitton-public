using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ExtractedFieldTests
{
    [Fact]
    public void An_extracted_value_carries_what_the_provider_said_about_it()
    {
        var field = ExtractedField<Money>.Extracted(Money.From(129.50m, "SEK"), 0.94m, "129,50");

        Assert.Equal(Money.From(129.50m, "SEK"), field.Value);
        Assert.Equal(0.94m, field.Confidence);
        Assert.Equal("129,50", field.OriginalText);
        Assert.False(field.WasUserCorrected);
    }

    [Fact]
    public void A_provider_that_did_not_say_how_sure_it_was_is_not_recorded_as_unsure()
    {
        Assert.Null(ExtractedField<string>.Extracted("ICA Maxi").Confidence);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_ends_of_the_confidence_range_are_allowed(double confidence)
    {
        Assert.Equal((decimal)confidence, ExtractedField<string>.Extracted("x", (decimal)confidence).Confidence);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(94)]
    public void A_confidence_outside_the_range_is_refused(double confidence)
    {
        var failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => ExtractedField<string>.Extracted("x", (decimal)confidence));

        Assert.Equal("confidence", failure.ParamName);
    }

    [Fact]
    public void A_value_a_person_typed_has_no_confidence_and_is_already_theirs()
    {
        var field = ExtractedField<Money>.EnteredByUser(Money.From(42m, "SEK"));

        Assert.Equal(Money.From(42m, "SEK"), field.Value);
        Assert.Null(field.Confidence);
        Assert.Null(field.OriginalText);
        Assert.True(field.WasUserCorrected);
    }

    [Fact]
    public void Correcting_a_field_keeps_what_the_provider_got_wrong()
    {
        var extracted = ExtractedField<Money>.Extracted(Money.From(129.50m, "SEK"), 0.94m, "129,50");

        var corrected = extracted.CorrectedTo(Money.From(1129.50m, "SEK"));

        Assert.Equal(Money.From(1129.50m, "SEK"), corrected.Value);
        Assert.True(corrected.WasUserCorrected);

        Assert.Equal(0.94m, corrected.Confidence);
        Assert.Equal("129,50", corrected.OriginalText);
    }

    [Fact]
    public void The_field_that_was_corrected_is_unchanged()
    {
        var extracted = ExtractedField<Money>.Extracted(Money.From(129.50m, "SEK"), 0.94m);

        extracted.CorrectedTo(Money.From(1129.50m, "SEK"));

        Assert.Equal(Money.From(129.50m, "SEK"), extracted.Value);
        Assert.False(extracted.WasUserCorrected);
    }

    [Fact]
    public void Agreeing_with_the_provider_is_not_correcting_it()
    {
        var extracted = ExtractedField<Money>.Extracted(Money.From(129.50m, "SEK"), 0.94m);

        var unchanged = extracted.CorrectedTo(Money.From(129.5m, "SEK"));

        Assert.Same(extracted, unchanged);
        Assert.False(unchanged.WasUserCorrected);
    }

    [Fact]
    public void Correcting_a_correction_stays_corrected()
    {
        var field = ExtractedField<string>
            .Extracted("ICA", 0.30m, "1CA")
            .CorrectedTo("ICA Maxi")
            .CorrectedTo("ICA Maxi Häggvik");

        Assert.Equal("ICA Maxi Häggvik", field.Value);
        Assert.True(field.WasUserCorrected);
        Assert.Equal("1CA", field.OriginalText);
    }

    [Fact]
    public void Two_fields_that_say_the_same_thing_are_the_same_value()
    {
        Assert.Equal(
            ExtractedField<string>.Extracted("ICA", 0.9m, "ICA"),
            ExtractedField<string>.Extracted("ICA", 0.9m, "ICA"));
    }

    [Fact]
    public void A_corrected_field_is_not_equal_to_the_extraction_it_replaced()
    {
        var extracted = ExtractedField<string>.Extracted("ICA", 0.9m, "ICA");

        Assert.NotEqual(extracted, extracted.CorrectedTo("Coop"));
    }

    [Fact]
    public void A_field_with_no_value_is_no_field()
    {
        Assert.Throws<ArgumentNullException>(() => ExtractedField<string>.Extracted(null!));
        Assert.Throws<ArgumentNullException>(() => ExtractedField<string>.EnteredByUser(null!));
        Assert.Throws<ArgumentNullException>(
            () => ExtractedField<string>.Extracted("ICA").CorrectedTo(null!));
    }

    [Fact]
    public void A_restored_field_is_exactly_what_it_was_stored_as()
    {
        var field = ExtractedField<string>.Restore("ICA Maxi", 0.94m, "ICA MAXI", wasUserCorrected: true);

        Assert.Equal("ICA Maxi", field.Value);
        Assert.Equal(0.94m, field.Confidence);
        Assert.Equal("ICA MAXI", field.OriginalText);
        Assert.True(field.WasUserCorrected);
    }

    [Fact]
    public void A_restored_field_can_be_corrected_to_what_it_already_says_and_stay_corrected()
    {
        var field = ExtractedField<string>.Restore("ICA Maxi", 0.94m, "ICA MAXI", wasUserCorrected: true);

        Assert.True(field.CorrectedTo("ICA Maxi").WasUserCorrected);
    }

    [Fact]
    public void A_restored_field_refuses_a_confidence_that_is_not_a_fraction_of_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ExtractedField<string>.Restore("ICA", 1.5m, null, wasUserCorrected: false));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => ExtractedField<string>.Restore("ICA", -0.1m, null, wasUserCorrected: false));
    }

    [Fact]
    public void A_restored_field_refuses_a_missing_value() =>
        Assert.Throws<ArgumentNullException>(
            () => ExtractedField<string>.Restore(null!, null, null, wasUserCorrected: false));
}
