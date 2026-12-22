using System.Globalization;

namespace SevenwandsConsoleTool;

/// <summary>
/// Lit la quantité saisie après un clic sur + ou −.
/// Un champ laissé vide vaut 1, comme un simple clic auparavant.
/// </summary>
public static class QuantityInput
{
    public const int Max = 1_000_000;

    public static bool TryParse(string? text, out int quantity)
    {
        // Les espaces (y compris insécables) sont des séparateurs de milliers : "1 500".
        var digits = string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));

        if (digits.Length == 0)
        {
            quantity = 1;
            return true;
        }

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out quantity)
            && quantity is > 0 and <= Max;
    }
}
