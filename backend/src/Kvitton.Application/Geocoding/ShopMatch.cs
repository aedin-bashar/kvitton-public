using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Geocoding;

public sealed record ShopCandidate(string? Name, string? Street, string? PostalCode, string? Town);

/// <summary>Picks the one shop that a name on a receipt can mean, or none when that is uncertain.</summary>
public static class ShopMatch
{
    private static readonly string[] GenericWords = ["stormarknad", "supermarket", "butik", "ab"];

    /// <summary>The whole name first, then without its last word, which may be spelled wrong.</summary>
    public static IReadOnlyList<string> Searches(string shopText, string? town)
    {
        ArgumentNullException.ThrowIfNull(shopText);

        var words = shopText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var searches = new List<string> { WithTown(words, town) };

        if (words.Length > 2)
        {
            searches.Add(WithTown(words[..^1], town));
        }

        return searches;
    }

    /// <summary>
    /// Returns the index of the match. Uncertain is true when shops fit but none can be singled out.
    /// </summary>
    public static (int? Index, bool Uncertain) Find(
        string shopText, string? postalCode, string? town, IReadOnlyList<ShopCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var receipt = ShopWords.Of(shopText);
        var possible = Enumerable.Range(0, candidates.Count)
            .Where(index => CouldBe(receipt, postalCode, town, candidates[index]))
            .ToArray();

        return possible is [var only] && AddsNothing(receipt, candidates[only])
            ? (only, false)
            : (null, possible.Length > 0);
    }

    private static bool CouldBe(
        IReadOnlyList<string> receipt, string? postalCode, string? town, ShopCandidate shop)
    {
        var shopTown = ShopWords.Of(shop.Town);
        if (shopTown.Count == 0
            || !(town is null ? shopTown.All(receipt.Contains) : shopTown.SequenceEqual(ShopWords.Of(town)))
            || (postalCode is not null && Digits(postalCode) != Digits(shop.PostalCode)))
        {
            return false;
        }

        var name = ShopWords.Of(shop.Name);
        var street = ShopWords.Of(shop.Street);
        var distinct = receipt.Except(shopTown).Except(GenericWords).ToArray();

        return distinct.Length > 0
            && name.Contains(distinct[0])
            && distinct.All(word => name.Contains(word) || street.Contains(word));
    }

    // "Willys" on a receipt must not become "Willys Hemma" on the map.
    private static bool AddsNothing(IReadOnlyList<string> receipt, ShopCandidate shop) =>
        !ShopWords.Of(shop.Name)
            .Except(receipt)
            .Except(ShopWords.Of(shop.Town))
            .Except(GenericWords)
            .Any();

    private static string WithTown(string[] words, string? town)
    {
        var text = string.Join(' ', words);

        return town is null || ShopWords.Of(town).All(ShopWords.Of(text).Contains) ? text : $"{text} {town}";
    }

    private static string Digits(string? text) => string.Concat((text ?? string.Empty).Where(char.IsDigit));
}
