using Kvitton.Domain.Categories;

namespace Kvitton.Domain.Tests.Categories;

public class CategoryIdTests
{
    [Fact]
    public void An_id_wraps_the_guid_it_was_given()
    {
        var value = Guid.NewGuid();

        Assert.Equal(value, new CategoryId(value).Value);
    }

    [Fact]
    public void The_empty_guid_is_not_an_id()
    {
        Assert.Throws<ArgumentException>(() => new CategoryId(Guid.Empty));
    }

    [Fact]
    public void A_new_id_is_a_new_id()
    {
        Assert.NotEqual(CategoryId.New(), CategoryId.New());
    }

    [Fact]
    public void Two_ids_over_the_same_guid_are_the_same_id()
    {
        var value = Guid.NewGuid();

        Assert.Equal(new CategoryId(value), new CategoryId(value));
    }

    [Fact]
    public void It_reads_as_the_guid()
    {
        var value = Guid.NewGuid();

        Assert.Equal(value.ToString(), new CategoryId(value).ToString());
    }
}
