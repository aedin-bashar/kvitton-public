using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Quotas;

public class AnalysisQuotaReservationTests
{
    private const string July = "2026-07";

    private static readonly DateTimeOffset ReservedAt = new(2026, 7, 4, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Later = ReservedAt.AddMinutes(20);

    private static readonly (string Name, QuotaReservationStatus To, bool Spent, Action<AnalysisQuotaReservation, DateTimeOffset> Settle)[] Settlers =
    [
        (nameof(AnalysisQuotaReservation.Complete), QuotaReservationStatus.Completed, true,
            (reservation, now) => reservation.Complete(now)),
        (nameof(AnalysisQuotaReservation.Release), QuotaReservationStatus.Released, false,
            (reservation, now) => reservation.Release(now)),
        (nameof(AnalysisQuotaReservation.MarkUncertain), QuotaReservationStatus.Uncertain, true,
            (reservation, now) => reservation.MarkUncertain(now)),
    ];

    public static TheoryData<int, int> SettlerPairs
    {
        get
        {
            var pairs = new TheoryData<int, int>();

            for (var first = 0; first < Settlers.Length; first++)
            {
                for (var second = 0; second < Settlers.Length; second++)
                {
                    pairs.Add(first, second);
                }
            }

            return pairs;
        }
    }

    private static AnalysisQuotaReservation Reserve(int pageCount = 1) =>
        AnalysisQuotaReservation.Reserve(
            Guid.NewGuid(),
            ReceiptId.New(),
            Guid.NewGuid(),
            July,
            pageCount,
            ReservedAt);

    [Fact]
    public void A_new_reservation_is_held_and_nothing_has_been_spent_yet()
    {
        var reservation = Reserve();

        Assert.Equal(QuotaReservationStatus.Reserved, reservation.Status);
        Assert.True(reservation.IsOutstanding);
        Assert.Equal(July, reservation.PeriodKey);
        Assert.Equal(1, reservation.PageCount);
        Assert.Equal(ReservedAt, reservation.ReservedAtUtc);
        Assert.Null(reservation.CompletedAtUtc);
    }

    [Fact]
    public void A_reservation_names_the_receipt_and_the_user_it_is_charged_to()
    {
        var receiptId = ReceiptId.New();
        var userId = Guid.NewGuid();

        var reservation = AnalysisQuotaReservation.Reserve(
            Guid.NewGuid(), receiptId, userId, July, 1, ReservedAt);

        Assert.Equal(receiptId, reservation.ReceiptId);
        Assert.Equal(userId, reservation.UserId);
    }

    [Fact]
    public void A_reservation_must_name_a_receipt_a_user_and_a_month()
    {
        Assert.Throws<ArgumentException>(() => AnalysisQuotaReservation.Reserve(
            Guid.Empty, ReceiptId.New(), Guid.NewGuid(), July, 1, ReservedAt));

        Assert.Throws<ArgumentException>(() => AnalysisQuotaReservation.Reserve(
            Guid.NewGuid(), default, Guid.NewGuid(), July, 1, ReservedAt));

        Assert.Throws<ArgumentException>(() => AnalysisQuotaReservation.Reserve(
            Guid.NewGuid(), ReceiptId.New(), Guid.Empty, July, 1, ReservedAt));

        Assert.Throws<ArgumentException>(() => AnalysisQuotaReservation.Reserve(
            Guid.NewGuid(), ReceiptId.New(), Guid.NewGuid(), "2026-13", 1, ReservedAt));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_reservation_is_for_at_least_one_page(int pageCount) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Reserve(pageCount));

    [Fact]
    public void A_completed_reservation_records_when_the_page_was_spent()
    {
        var reservation = Reserve();

        reservation.Complete(Later);

        Assert.Equal(QuotaReservationStatus.Completed, reservation.Status);
        Assert.False(reservation.IsOutstanding);
        Assert.Equal(Later, reservation.CompletedAtUtc);
    }

    [Fact]
    public void An_uncertain_reservation_is_spent_as_surely_as_a_completed_one()
    {
        var reservation = Reserve();

        reservation.MarkUncertain(Later);

        Assert.Equal(QuotaReservationStatus.Uncertain, reservation.Status);
        Assert.False(reservation.IsOutstanding);
        Assert.Equal(Later, reservation.CompletedAtUtc);
    }

    [Fact]
    public void A_released_reservation_has_no_spent_instant_because_nothing_was_spent()
    {
        var reservation = Reserve();

        reservation.Release(Later);

        Assert.Equal(QuotaReservationStatus.Released, reservation.Status);
        Assert.False(reservation.IsOutstanding);
        Assert.Null(reservation.CompletedAtUtc);
    }

    [Fact]
    public void The_spent_instant_is_in_utc_whatever_offset_it_was_handed()
    {
        var stockholm = new DateTimeOffset(2026, 7, 4, 14, 20, 0, TimeSpan.FromHours(2));
        var reservation = Reserve();

        reservation.Complete(stockholm);

        Assert.Equal(TimeSpan.Zero, reservation.CompletedAtUtc!.Value.Offset);
        Assert.Equal(stockholm, reservation.CompletedAtUtc);
    }

    [Theory]
    [MemberData(nameof(SettlerPairs))]
    public void A_reservation_is_settled_exactly_once(int firstIndex, int secondIndex)
    {
        var first = Settlers[firstIndex];
        var second = Settlers[secondIndex];
        var reservation = Reserve();

        first.Settle(reservation, Later);

        var thrown = Assert.Throws<QuotaLedgerException>(
            () => second.Settle(reservation, Later.AddMinutes(1)));

        Assert.Contains(first.To.ToString(), thrown.Message, StringComparison.Ordinal);
        Assert.Contains(second.To.ToString(), thrown.Message, StringComparison.Ordinal);

        Assert.Equal(first.To, reservation.Status);
        Assert.Equal(first.Spent ? Later : null, reservation.CompletedAtUtc);
    }
}
