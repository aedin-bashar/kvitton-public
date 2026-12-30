using Kvitton.Infrastructure.Identity;

namespace Kvitton.Infrastructure.Tests.Identity;

public class RefreshTokenFamilyTests
{
    private static Guid Token(int number) =>
        new($"00000000-0000-0000-0000-{number:D12}");

    private static List<RefreshTokenLink> Chain(params int[] numbers) =>
        [.. numbers.Select((number, index) => new RefreshTokenLink(
            Token(number),
            index == numbers.Length - 1 ? null : Token(numbers[index + 1])))];

    [Fact]
    public void A_token_that_was_never_rotated_is_its_own_family()
    {
        var family = RefreshTokenService.FamilyOf(Token(1), Chain(1));

        Assert.Equal([Token(1)], family);
    }

    [Fact]
    public void The_family_of_a_token_in_the_middle_reaches_both_ends()
    {
        var family = RefreshTokenService.FamilyOf(Token(3), Chain(1, 2, 3, 4, 5));

        Assert.Equal(
            [Token(1), Token(2), Token(3), Token(4), Token(5)],
            family.OrderBy(id => id).ToList());
    }

    [Fact]
    public void The_family_of_the_root_reaches_the_leaf()
    {
        var family = RefreshTokenService.FamilyOf(Token(1), Chain(1, 2, 3));

        Assert.Equal(3, family.Count);
        Assert.Contains(Token(3), family);
    }

    [Fact]
    public void The_family_of_the_leaf_reaches_the_root()
    {
        var family = RefreshTokenService.FamilyOf(Token(3), Chain(1, 2, 3));

        Assert.Equal(3, family.Count);
        Assert.Contains(Token(1), family);
    }

    [Fact]
    public void A_second_login_on_the_same_account_is_a_different_family()
    {
        List<RefreshTokenLink> tokens = [.. Chain(1, 2, 3), .. Chain(10, 11)];

        var family = RefreshTokenService.FamilyOf(Token(2), tokens);

        Assert.Equal(3, family.Count);
        Assert.DoesNotContain(Token(10), family);
        Assert.DoesNotContain(Token(11), family);
    }

    [Fact]
    public void A_branch_is_collected_too()
    {
        List<RefreshTokenLink> tokens =
        [
            new(Token(1), Token(3)),
            new(Token(2), Token(3)),
            new(Token(3), null),
        ];

        var family = RefreshTokenService.FamilyOf(Token(1), tokens);

        Assert.Equal(
            [Token(1), Token(2), Token(3)],
            family.OrderBy(id => id).ToList());
    }

    [Fact]
    public void A_cycle_terminates()
    {
        List<RefreshTokenLink> tokens =
        [
            new(Token(1), Token(2)),
            new(Token(2), Token(1)),
        ];

        var family = RefreshTokenService.FamilyOf(Token(1), tokens);

        Assert.Equal(2, family.Count);
    }

    [Fact]
    public void A_token_absent_from_the_links_is_still_its_own_family()
    {
        var family = RefreshTokenService.FamilyOf(Token(7), []);

        Assert.Equal([Token(7)], family);
    }
}
