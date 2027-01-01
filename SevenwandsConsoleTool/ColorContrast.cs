using System.Globalization;

namespace SevenwandsConsoleTool;

/// <summary>
/// Lisibilité des couleurs « #RRGGBB » selon WCAG 2.2 : 4,5:1 pour le texte,
/// 3:1 pour les contours et les barres.
/// </summary>
public static class ColorContrast
{
    public const double TextMinimum = 4.5;

    private const string White = "#FFFFFF";

    public static double Ratio(string first, string second)
    {
        double a = Luminance(Parse(first)), b = Luminance(Parse(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Couleur vue quand <paramref name="foreground"/> est posée avec cette opacité.</summary>
    public static string Blend(string foreground, string background, double opacity)
    {
        var (fr, fg, fb) = Parse(foreground);
        var (br, bg, bb) = Parse(background);
        return $"#{Mix(fr, br, opacity):X2}{Mix(fg, bg, opacity):X2}{Mix(fb, bb, opacity):X2}";
    }

    /// <summary>
    /// La couleur telle quelle si elle se lit sur ce fond, sinon éclaircie vers le blanc
    /// juste assez pour l'être. Une couleur absente ou illisible devient blanche.
    /// </summary>
    public static string Readable(string? color, string background)
    {
        if (!TryParse(color, out _)) return White;

        for (int step = 0; step <= 20; step++)
        {
            string candidate = Blend(White, color!, step / 20d);
            if (Ratio(candidate, background) >= TextMinimum) return candidate;
        }
        return White;
    }

    private static int Mix(int top, int bottom, double opacity) =>
        (int)Math.Round(top * opacity + bottom * (1 - opacity), MidpointRounding.AwayFromZero);

    private static (int R, int G, int B) Parse(string color) =>
        TryParse(color, out var rgb) ? rgb : throw new FormatException($"Couleur attendue au format #RRGGBB : {color}");

    private static bool TryParse(string? color, out (int R, int G, int B) rgb)
    {
        rgb = default;
        if (color is not { Length: 7 } || color[0] != '#') return false;
        if (!int.TryParse(color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value))
            return false;

        rgb = (value >> 16, (value >> 8) & 0xFF, value & 0xFF);
        return true;
    }

    private static double Luminance((int R, int G, int B) color)
    {
        static double Channel(int value)
        {
            double c = value / 255d;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }
}
