using System.Text;

namespace Kvitton.Domain.Merchants;

/// <summary>Splits a shop, town or street name into words that ignore case, accents and punctuation.</summary>
public static class ShopWords
{
    public static IReadOnlyList<string> Of(string? text)
    {
        var words = new List<string>();
        var word = new StringBuilder();

        foreach (var character in (text ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(character))
            {
                word.Append(char.ToLowerInvariant(character));
            }
            else if ((char.IsWhiteSpace(character) || character is ',' or '-' or '/' or '&') && word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }
}
