using System.Text;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class FileHashTests
{
    private const string HashOfAbc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    [Fact]
    public void The_hash_is_sha256()
    {
        Assert.Equal(HashOfAbc, FileHash.Compute("abc"u8).ToHex());
    }

    [Fact]
    public void The_same_bytes_hash_to_the_same_value()
    {
        var content = Encoding.UTF8.GetBytes("a photograph of a receipt");

        var sameByOperator = FileHash.Compute(content) == FileHash.Compute(content);

        Assert.Equal(FileHash.Compute(content), FileHash.Compute(content.ToArray()));
        Assert.Equal(FileHash.Compute(content).GetHashCode(), FileHash.Compute(content).GetHashCode());
        Assert.True(sameByOperator);
    }

    [Fact]
    public void One_byte_of_difference_is_a_different_hash()
    {
        var differentByOperator = FileHash.Compute("receipt"u8) != FileHash.Compute("receipts"u8);

        Assert.NotEqual(FileHash.Compute("receipt"u8), FileHash.Compute("receipts"u8));
        Assert.True(differentByOperator);
    }

    [Fact]
    public void Empty_content_still_hashes()
    {
        Assert.Equal(FileHash.SizeInBytes, FileHash.Compute([]).ToArray().Length);
    }

    [Fact]
    public void A_hash_is_never_equal_to_nothing()
    {
        FileHash? hash = FileHash.Compute("abc"u8);
        FileHash? missing = null;

        var equalToNothing = hash == missing;
        var differentFromNothing = hash != missing;
        var nothingEqualsNothing = missing == null;

        Assert.False(hash.Equals(null));
        Assert.False(equalToNothing);
        Assert.True(differentFromNothing);
        Assert.True(nothingEqualsNothing);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    public void Anything_that_is_not_thirty_two_bytes_is_not_a_hash(int length)
    {
        var failure = Assert.Throws<ArgumentException>(() => FileHash.FromBytes(new byte[length]));

        Assert.Equal("hash", failure.ParamName);
    }

    [Fact]
    public void Bytes_read_back_from_storage_give_the_hash_that_was_stored()
    {
        var hash = FileHash.Compute("abc"u8);

        Assert.Equal(hash, FileHash.FromBytes(hash.ToArray()));
    }

    [Fact]
    public void The_bytes_handed_out_are_a_copy()
    {
        var hash = FileHash.Compute("abc"u8);
        var bytes = hash.ToArray();

        bytes[0] ^= 0xFF;

        Assert.Equal(HashOfAbc, hash.ToHex());
        Assert.NotEqual(bytes, hash.ToArray());
    }

    [Fact]
    public void The_bytes_taken_in_are_a_copy()
    {
        var bytes = FileHash.Compute("abc"u8).ToArray();
        var hash = FileHash.FromBytes(bytes);

        bytes[0] ^= 0xFF;

        Assert.Equal(HashOfAbc, hash.ToHex());
    }

    [Fact]
    public void A_hash_reads_as_lower_case_hexadecimal()
    {
        Assert.Equal(HashOfAbc, FileHash.Compute("abc"u8).ToString());
    }

    [Fact]
    public void A_hash_survives_the_round_trip_through_text()
    {
        var hash = FileHash.Compute("abc"u8);

        Assert.Equal(hash, FileHash.Parse(hash.ToHex()));
    }

    [Fact]
    public void Case_does_not_matter_when_reading_a_hash()
    {
        Assert.Equal(FileHash.Parse(HashOfAbc), FileHash.Parse(HashOfAbc.ToUpperInvariant()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ba7816bf")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015add")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a!")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a ")]
    [InlineData("0x7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    public void What_a_client_sent_is_only_a_hash_if_it_looks_like_one(string? hex)
    {
        Assert.False(FileHash.TryParse(hex, out var hash));
        Assert.Null(hash);
    }

    [Fact]
    public void Parsing_something_that_is_not_a_hash_throws()
    {
        var failure = Assert.Throws<ArgumentException>(() => FileHash.Parse("not a hash"));

        Assert.Equal("hex", failure.ParamName);
    }

    [Fact]
    public void Equal_hashes_land_in_the_same_bucket()
    {
        var hashes = new HashSet<FileHash> { FileHash.Compute("abc"u8), FileHash.Compute("abc"u8) };

        Assert.Single(hashes);
        Assert.Contains(FileHash.Parse(HashOfAbc), hashes);
    }
}
