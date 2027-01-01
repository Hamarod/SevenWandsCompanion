using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SevenwandsConsoleTool;

/// <summary>Interprétation des textes lus à l'écran pendant une récolte.</summary>
public static partial class HarvestText
{
    private const string AddedWord = "ajoute";

    // "2x", "12 x" ; la reconnaissance confond 1 avec l, I ou |, et 0 avec O.
    [GeneratedRegex(@"(?<![\p{L}\d])([0-9lIOo|]{1,3})\s?[xX×](?!\p{L})")]
    private static partial Regex QuantityPattern();

    /// <summary>Minuscules, sans accents, ponctuation ni pluriels, pour comparer deux lectures.</summary>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        var words = builder.ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Length > 2 ? w.TrimEnd('s') : w);
        return string.Join(' ', words);
    }

    /// <summary>Vrai si le texte est celui de l'encart « Ajouté ».</summary>
    public static bool IsAddedPopup(string text) => Normalize(text).Split(' ').Contains(AddedWord);

    /// <summary>Quantité affichée dans l'encart ; 1 si elle n'est pas lue clairement.</summary>
    public static int ReadQuantity(string text) => TryReadQuantity(text) ?? 1;

    /// <summary>Quantité affichée dans l'encart, ou null si aucune n'est lisible.</summary>
    public static int? TryReadQuantity(string text)
    {
        var match = QuantityPattern().Match(text);
        if (!match.Success) return null;

        string digits = match.Groups[1].Value
            .Replace('l', '1').Replace('I', '1').Replace('|', '1')
            .Replace('O', '0').Replace('o', '0');
        return int.TryParse(digits, out int quantity) && quantity > 0 ? quantity : null;
    }
}
