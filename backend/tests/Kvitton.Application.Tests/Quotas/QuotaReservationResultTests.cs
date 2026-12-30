using Kvitton.Application.Quotas;

namespace Kvitton.Application.Tests.Quotas;

public class QuotaReservationResultTests
{
    private const string July = "2026-07";

    [Fact]
    public void A_reserved_page_names_its_reservation_its_month_and_its_count()
    {
        var id = Guid.NewGuid();

        var result = QuotaReservationResult.Reserved(id, July, pageCount: 1);

        Assert.Equal(QuotaReservationOutcome.Reserved, result.Outcome);
        Assert.True(result.IsReserved);
        Assert.Equal(id, result.ReservationId);
        Assert.Equal(July, result.PeriodKey);
        Assert.Equal(1, result.PageCount);
    }

    [Fact]
    public void A_reserved_page_cannot_be_held_by_nothing() =>
        Assert.Throws<ArgumentException>(
            () => QuotaReservationResult.Reserved(Guid.Empty, July, pageCount: 1));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_reservation_is_for_at_least_one_page(int pages) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => QuotaReservationResult.Reserved(Guid.NewGuid(), July, pages));

    [Fact]
    public void Every_refusal_still_names_the_month()
    {
        Assert.Equal(July, QuotaReservationResult.GlobalQuotaExhausted(July).PeriodKey);
        Assert.Equal(July, QuotaReservationResult.UserCapReached(July).PeriodKey);
        Assert.Equal(July, QuotaReservationResult.Contended(July).PeriodKey);
    }

    [Fact]
    public void A_refusal_holds_no_reservation_and_no_pages()
    {
        foreach (var result in new[]
        {
            QuotaReservationResult.GlobalQuotaExhausted(July),
            QuotaReservationResult.UserCapReached(July),
            QuotaReservationResult.Contended(July),
        })
        {
            Assert.False(result.IsReserved);
            Assert.Equal(Guid.Empty, result.ReservationId);
            Assert.Equal(0, result.PageCount);
        }
    }

    [Fact]
    public void The_three_refusals_are_distinguishable()
    {
        Assert.Equal(
            QuotaReservationOutcome.GlobalQuotaExhausted,
            QuotaReservationResult.GlobalQuotaExhausted(July).Outcome);

        Assert.Equal(
            QuotaReservationOutcome.UserCapReached,
            QuotaReservationResult.UserCapReached(July).Outcome);

        Assert.Equal(
            QuotaReservationOutcome.Contended,
            QuotaReservationResult.Contended(July).Outcome);
    }

    [Theory]
    [InlineData("2026-7")]
    [InlineData("2026-13")]
    [InlineData("")]
    public void A_result_cannot_name_a_month_the_ledger_would_refuse(string key)
    {
        Assert.Throws<ArgumentException>(() => QuotaReservationResult.GlobalQuotaExhausted(key));
        Assert.Throws<ArgumentException>(() => QuotaReservationResult.UserCapReached(key));
        Assert.Throws<ArgumentException>(() => QuotaReservationResult.Contended(key));
        Assert.Throws<ArgumentException>(() => QuotaReservationResult.Reserved(Guid.NewGuid(), key, 1));
    }

    [Fact]
    public void It_prints_as_the_sentence_it_is()
    {
        Assert.Equal(
            "UserCapReached(2026-07)",
            QuotaReservationResult.UserCapReached(July).ToString());

        Assert.StartsWith(
            "Reserved(1 page(s) in 2026-07",
            QuotaReservationResult.Reserved(Guid.NewGuid(), July, 1).ToString(),
            StringComparison.Ordinal);
    }
}
