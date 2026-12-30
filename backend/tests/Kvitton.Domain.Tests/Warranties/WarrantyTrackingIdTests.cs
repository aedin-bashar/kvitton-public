using Kvitton.Domain.Warranties;

namespace Kvitton.Domain.Tests.Warranties;

public class WarrantyTrackingIdTests
{
    [Fact]
    public void It_wraps_a_real_guid()
    {
        var value = Guid.NewGuid();

        var id = new WarrantyTrackingId(value);

        Assert.Equal(value, id.Value);
    }

    [Fact]
    public void The_empty_guid_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new WarrantyTrackingId(Guid.Empty));
    }

    [Fact]
    public void New_mints_a_distinct_id_each_time()
    {
        Assert.NotEqual(WarrantyTrackingId.New(), WarrantyTrackingId.New());
    }

    [Fact]
    public void Two_ids_over_the_same_guid_are_equal()
    {
        var value = Guid.NewGuid();

        Assert.Equal(new WarrantyTrackingId(value), new WarrantyTrackingId(value));
    }
}
