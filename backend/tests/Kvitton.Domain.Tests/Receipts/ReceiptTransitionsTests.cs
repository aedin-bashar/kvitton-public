using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptTransitionsTests
{
    private static readonly ReceiptTransition[] SpecSection61 =
    [
        new(ReceiptStatus.Uploaded, ReceiptStatus.Queued),
        new(ReceiptStatus.Queued, ReceiptStatus.Processing),
        new(ReceiptStatus.Queued, ReceiptStatus.WaitingForQuota),
        new(ReceiptStatus.Processing, ReceiptStatus.NeedsReview),
        new(ReceiptStatus.Processing, ReceiptStatus.Confirmed),
        new(ReceiptStatus.Processing, ReceiptStatus.WaitingForQuota),
        new(ReceiptStatus.Processing, ReceiptStatus.Failed),
        new(ReceiptStatus.Processing, ReceiptStatus.Queued),
        new(ReceiptStatus.WaitingForQuota, ReceiptStatus.Queued),
        new(ReceiptStatus.NeedsReview, ReceiptStatus.Queued),
        new(ReceiptStatus.NeedsReview, ReceiptStatus.Confirmed),
        new(ReceiptStatus.Confirmed, ReceiptStatus.NeedsReview),
        new(ReceiptStatus.Confirmed, ReceiptStatus.Queued),
        new(ReceiptStatus.Failed, ReceiptStatus.Queued),
    ];

    public static TheoryData<ReceiptStatus, ReceiptStatus> EveryPairOfStatuses()
    {
        var pairs = new TheoryData<ReceiptStatus, ReceiptStatus>();

        foreach (var from in Enum.GetValues<ReceiptStatus>())
        {
            foreach (var to in Enum.GetValues<ReceiptStatus>())
            {
                pairs.Add(from, to);
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(EveryPairOfStatuses))]
    public void A_pair_is_allowed_exactly_when_the_specification_lists_it(
        ReceiptStatus from,
        ReceiptStatus to)
    {
        Assert.Equal(
            SpecSection61.Contains(new ReceiptTransition(from, to)),
            ReceiptTransitions.IsAllowed(from, to));
    }

    [Fact]
    public void The_table_is_the_moves_the_specification_lists()
    {
        Assert.Equal(
            SpecSection61.OrderBy(move => move.From).ThenBy(move => move.To),
            ReceiptTransitions.All.OrderBy(move => move.From).ThenBy(move => move.To));
    }

    [Fact]
    public void No_move_is_listed_twice()
    {
        Assert.Equal(ReceiptTransitions.All.Count, ReceiptTransitions.All.Distinct().Count());
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public void Standing_still_is_not_a_move(ReceiptStatus status)
    {
        Assert.False(ReceiptTransitions.IsAllowed(status, status));
    }

    [Fact]
    public void The_unassigned_status_can_neither_be_left_nor_reached()
    {
        var unassigned = default(ReceiptStatus);

        foreach (var status in Enum.GetValues<ReceiptStatus>())
        {
            Assert.False(ReceiptTransitions.IsAllowed(unassigned, status));
            Assert.False(ReceiptTransitions.IsAllowed(status, unassigned));
        }
    }

    [Fact]
    public void Every_status_except_the_first_can_be_arrived_at()
    {
        var reachable = ReceiptTransitions.All.Select(move => move.To).ToHashSet();

        foreach (var status in Enum.GetValues<ReceiptStatus>().Where(s => s is not ReceiptStatus.Uploaded))
        {
            Assert.Contains(status, reachable);
        }

        Assert.DoesNotContain(ReceiptStatus.Uploaded, reachable);
    }

    [Fact]
    public void A_move_reads_as_the_two_statuses()
    {
        Assert.Equal(
            "Processing → NeedsReview",
            new ReceiptTransition(ReceiptStatus.Processing, ReceiptStatus.NeedsReview).ToString());
    }
}
