using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Kvitton.Domain.Receipts;

public sealed record NormalisedItemName
{
    public const int MaxLength = ReceiptItemValues.MaxDescriptionLength;

    private static readonly FrozenSet<string> Units = new[]
    {
        "mg", "g", "gr", "hg", "kg",

        "ml", "cl", "dl", "l",

        "mm", "cm", "dm", "m",

        "st", "stk", "p", "pk", "pkt", "pack", "förp", "frp",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> Abbreviations =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["lättmj"] = "lättmjölk",
            ["mellanmj"] = "mellanmjölk",
            ["standardmj"] = "standardmjölk",
            ["filmj"] = "filmjölk",
            ["havredr"] = "havredryck",

            ["kyckl"] = "kyckling",
            ["kycklingfil"] = "kycklingfilé",
            ["fläskfil"] = "fläskfilé",
            ["köttf"] = "köttfärs",
            ["blandf"] = "blandfärs",

            ["jordgubb"] = "jordgubbar",
            ["apels"] = "apelsin",
            ["vitl"] = "vitlök",
            ["pot"] = "potatis",
            ["chokl"] = "choklad",
            ["smörg"] = "smörgås",

            ["eko"] = "ekologisk",
            ["ekol"] = "ekologisk",
            ["laktosfr"] = "laktosfri",
            ["glutenfr"] = "glutenfri",
            ["veg"] = "vegetarisk",
            ["naturl"] = "naturell",
            ["orig"] = "original",

            ["skiv"] = "skivad",
            ["riv"] = "riven",

            ["hushållsp"] = "hushållspapper",
            ["toapapp"] = "toapapper",
            ["tvättm"] = "tvättmedel",
            ["diskm"] = "diskmedel",

            ["förp"] = "förpackning",
            ["frp"] = "förpackning",
            ["inkl"] = "inklusive",
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private NormalisedItemName(string value) => Value = value;

    public string Value { get; }

    public static NormalisedItemName From(string description) =>
        TryFrom(description, out var name)
            ? name
            : throw new ArgumentException(
                $"'{description}' has nothing left to group on once its punctuation and its size "
                    + "are removed.",
                nameof(description));

    public static bool TryFrom(string? description, [NotNullWhen(true)] out NormalisedItemName? name)
    {
        name = null;

        if (string.IsNullOrWhiteSpace(description))
        {
            return false;
        }

        var tokens = Tokenize(description);

        StripSizes(tokens);

        var value = Join(tokens);

        if (value.Length is 0)
        {
            return false;
        }

        name = new NormalisedItemName(value);

        return true;
    }

    public override string ToString() => Value;

    private static List<Token> Tokenize(string description)
    {
        var tokens = new List<Token>();
        var folded = description.ToLowerInvariant();
        var builder = new StringBuilder(folded.Length);
        var building = TokenKind.None;

        for (var index = 0; index < folded.Length; index++)
        {
            var character = folded[index];

            if (building is TokenKind.Number
                && character is ',' or '.'
                && index + 1 < folded.Length
                && char.IsDigit(folded[index + 1]))
            {
                builder.Append('.');
                continue;
            }

            var kind = char.IsDigit(character)
                ? TokenKind.Number
                : char.IsLetter(character)
                    ? TokenKind.Word
                    : TokenKind.None;

            if (kind != building)
            {
                Flush(tokens, builder, building);
                building = kind;
            }

            if (kind is not TokenKind.None)
            {
                builder.Append(character);
            }
        }

        Flush(tokens, builder, building);

        return tokens;
    }

    private static void Flush(List<Token> tokens, StringBuilder builder, TokenKind kind)
    {
        if (kind is not TokenKind.None && builder.Length > 0)
        {
            tokens.Add(new Token(builder.ToString(), kind));
        }

        builder.Clear();
    }

    private static void StripSizes(List<Token> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            if (tokens[index].Kind is not TokenKind.Number)
            {
                continue;
            }

            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;

            if (next is null)
            {
                continue;
            }

            if (next.Kind is TokenKind.Word
                && next.Text is "x"
                && index + 2 < tokens.Count
                && tokens[index + 2].Kind is TokenKind.Number)
            {
                tokens.RemoveRange(index, 2);
                index--;
                continue;
            }

            if (next.Kind is TokenKind.Word && Units.Contains(next.Text))
            {
                tokens.RemoveRange(index, 2);
                index--;
            }
        }
    }

    private static string Join(List<Token> tokens)
    {
        var builder = new StringBuilder(MaxLength);

        foreach (var token in tokens)
        {
            var text = token.Kind is TokenKind.Word
                && Abbreviations.TryGetValue(token.Text, out var expansion)
                    ? expansion
                    : token.Text;

            var needed = builder.Length is 0 ? text.Length : text.Length + 1;

            if (builder.Length + needed > MaxLength)
            {
                break;
            }

            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(text);
        }

        return builder.ToString();
    }

    private enum TokenKind
    {
        None = 0,

        Word = 1,

        Number = 2,
    }

    private sealed record Token(string Text, TokenKind Kind);
}
