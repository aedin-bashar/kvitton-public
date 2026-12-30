using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptIdTests
{
    [Fact]
    public void Two_ids_over_the_same_guid_are_the_same_id()
    {
        var guid = Guid.NewGuid();

        Assert.Equal(new ReceiptId(guid), new ReceiptId(guid));
        Assert.Equal(new ReceiptId(guid).GetHashCode(), new ReceiptId(guid).GetHashCode());
    }

    [Fact]
    public void Different_guids_are_different_ids()
    {
        Assert.NotEqual(ReceiptId.New(), ReceiptId.New());
    }

    [Fact]
    public void A_new_id_is_never_the_empty_one()
    {
        Assert.NotEqual(Guid.Empty, ReceiptId.New().Value);
    }

    [Fact]
    public void The_empty_guid_is_not_an_id()
    {
        var failure = Assert.Throws<ArgumentException>(() => new ReceiptId(Guid.Empty));

        Assert.Equal("value", failure.ParamName);
    }

    [Fact]
    public void The_default_id_cannot_start_a_receipt()
    {
        Assert.Throws<ArgumentException>(
            () => Receipt.Upload(default, Guid.NewGuid(), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void A_receipt_without_an_owner_is_refused()
    {
        var failure = Assert.Throws<ArgumentException>(
            () => Receipt.Upload(ReceiptId.New(), Guid.Empty, DateTimeOffset.UtcNow));

        Assert.Equal("userId", failure.ParamName);
    }

    [Fact]
    public void An_id_reads_as_its_guid()
    {
        var guid = Guid.NewGuid();

        Assert.Equal(guid.ToString(), new ReceiptId(guid).ToString());
    }
}
