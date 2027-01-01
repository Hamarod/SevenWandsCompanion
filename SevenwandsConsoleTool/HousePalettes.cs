namespace SevenwandsConsoleTool;

/// <summary>Couleurs d'un thème de maison, au format « #RRGGBB ».</summary>
public sealed record HousePalette(
    string BackgroundDark,
    string BackgroundCard,
    string BorderColor,
    string TextSecondary,
    string AccentGold,
    string AccentOrange,
    string AccentGreen,
    string AccentBlue,
    string AccentRed,
    string AccentSecondary,
    string ButtonBackground,
    string ButtonBackgroundHover)
{
    public string TextPrimary => "#FFFFFF";

    public string ButtonText => "#FFFFFF";

    /// <summary>Les couleurs sous les noms de ressources utilisés par le XAML.</summary>
    public IReadOnlyDictionary<string, string> ToResources() => new Dictionary<string, string>
    {
        [nameof(BackgroundDark)] = BackgroundDark,
        [nameof(BackgroundCard)] = BackgroundCard,
        [nameof(BorderColor)] = BorderColor,
        [nameof(TextPrimary)] = TextPrimary,
        [nameof(TextSecondary)] = TextSecondary,
        ["TextAccent"] = AccentGold,
        [nameof(AccentGold)] = AccentGold,
        [nameof(AccentOrange)] = AccentOrange,
        [nameof(AccentGreen)] = AccentGreen,
        [nameof(AccentBlue)] = AccentBlue,
        [nameof(AccentRed)] = AccentRed,
        [nameof(AccentSecondary)] = AccentSecondary,
        [nameof(ButtonBackground)] = ButtonBackground,
        [nameof(ButtonBackgroundHover)] = ButtonBackgroundHover,
        [nameof(ButtonText)] = ButtonText
    };
}

/// <summary>La seule source des couleurs des thèmes.</summary>
public static class HousePalettes
{
    /// <summary>Alerte et suppression, identique pour toutes les maisons (DangerColor).</summary>
    public const string Danger = "#FF8A80";

    /// <summary>Opacité d'une commande terminée : grisée, mais toujours lisible.</summary>
    public const double CompletedOrderOpacity = 0.8;

    /// <summary>Thème tant qu'aucune maison n'est choisie.</summary>
    public static HousePalette Default { get; } = new(
        BackgroundDark: "#1A1D29", BackgroundCard: "#252836", BorderColor: "#2D3142",
        TextSecondary: "#B0B0B0", AccentGold: "#D4AF37",
        AccentOrange: "#FFA500", AccentGreen: "#4CAF50", AccentBlue: "#2196F3",
        AccentRed: "#F44336", AccentSecondary: "#D4AF37",
        ButtonBackground: "#2D3142", ButtonBackgroundHover: "#3D4152");

    public static IReadOnlyDictionary<string, HousePalette> Houses { get; } = new Dictionary<string, HousePalette>
    {
        ["Lombrasier"] = new(
            BackgroundDark: "#0D0808", BackgroundCard: "#2D1414", BorderColor: "#8B0000",
            TextSecondary: "#C0C0C0", AccentGold: "#D4AF37",
            AccentOrange: "#DC2626", AccentGreen: "#DC2626", AccentBlue: "#DC2626",
            AccentRed: "#8B0000", AccentSecondary: "#D4AF37",
            ButtonBackground: "#8B0000", ButtonBackgroundHover: "#A62020"),
        ["Vervenin"] = new(
            BackgroundDark: "#0A0F0A", BackgroundCard: "#1A2318", BorderColor: "#2F5233",
            TextSecondary: "#C0C0C0", AccentGold: "#C0C0C0",
            AccentOrange: "#10B981", AccentGreen: "#10B981", AccentBlue: "#10B981",
            AccentRed: "#059669", AccentSecondary: "#9CA3AF",
            ButtonBackground: "#2F5233", ButtonBackgroundHover: "#3F6943"),
        ["Briselune"] = new(
            BackgroundDark: "#0A0E1A", BackgroundCard: "#1E2A3A", BorderColor: "#1E3A8A",
            TextSecondary: "#C0C0C0", AccentGold: "#C0C0C0",
            AccentOrange: "#3B82F6", AccentGreen: "#3B82F6", AccentBlue: "#3B82F6",
            AccentRed: "#1E40AF", AccentSecondary: "#94A3B8",
            ButtonBackground: "#1E3A8A", ButtonBackgroundHover: "#2E4A9A"),
        ["Rongebois"] = new(
            BackgroundDark: "#1A1410", BackgroundCard: "#2A1F18", BorderColor: "#92400E",
            TextSecondary: "#D4D4D4", AccentGold: "#FCD34D",
            AccentOrange: "#F59E0B", AccentGreen: "#F59E0B", AccentBlue: "#F59E0B",
            AccentRed: "#92400E", AccentSecondary: "#FDE68A",
            ButtonBackground: "#92400E", ButtonBackgroundHover: "#A65020")
    };
}
