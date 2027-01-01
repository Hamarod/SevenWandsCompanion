namespace SevenwandsConsoleTool.Tests;

/// <summary>Chaque thème reste lisible (WCAG 2.2).</summary>
public sealed class HousePalettesTests
{
    private const string Default = "Défaut";

    private static readonly string[] Themes = ["Lombrasier", "Vervenin", "Briselune", "Rongebois", Default];

    private static HousePalette Palette(string house) =>
        house == Default ? HousePalettes.Default : HousePalettes.Houses[house];

    private static TheoryData<string, string> EveryTheme(params string[] items)
    {
        var data = new TheoryData<string, string>();
        foreach (var house in Themes)
            foreach (var item in items)
                data.Add(house, item);
        return data;
    }

    public static TheoryData<string> ThemeNames => new(Themes);

    private static void AssertContrast(double minimum, string foreground, string background)
    {
        double ratio = ColorContrast.Ratio(foreground, background);
        Assert.True(ratio >= minimum, $"{ratio:F2} < {minimum} ({foreground} sur {background})");
    }

    // Les listes ci-dessus sont écrites à la main : une maison ajoutée doit les faire échouer.
    [Fact]
    public void Houses_AreTheFourCoveredByTheseTests() =>
        Assert.Equal(
            Themes.Where(t => t != Default).Order(StringComparer.Ordinal),
            HousePalettes.Houses.Keys.Order(StringComparer.Ordinal));

    // Ligne de commande sélectionnée : statuts et stocks doivent rester lisibles dessus.
    public static TheoryData<string, string> SelectedRowCases =>
        EveryTheme("alerte", "en cours", "disponible", "texte", "secondaire", "accent");

    private static string RowColor(HousePalette p, string kind) => kind switch
    {
        "alerte" => HousePalettes.Danger,
        "en cours" => "#FFA500",
        "disponible" => "#90EE90",
        "texte" => p.TextPrimary,
        "secondaire" => p.TextSecondary,
        "accent" => p.AccentGold,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Couleur de ligne inconnue")
    };

    // La ligne sélectionnée prend le fond de page (plus sombre que la carte).
    [Theory]
    [MemberData(nameof(SelectedRowCases))]
    public void SelectedRow_IsReadable(string house, string kind)
    {
        var p = Palette(house);

        AssertContrast(4.5, RowColor(p, kind), p.BackgroundDark);
    }

    [Theory]
    [MemberData(nameof(SelectedRowCases))]
    public void SelectedCompletedRow_IsReadable(string house, string kind)
    {
        var p = Palette(house);
        double opacity = HousePalettes.CompletedOrderOpacity;

        AssertContrast(4.5,
            ColorContrast.Blend(RowColor(p, kind), p.BackgroundCard, opacity),
            ColorContrast.Blend(p.BackgroundDark, p.BackgroundCard, opacity));
    }

    // La sélection se voit grâce à une barre dorée, y compris sur une ligne terminée.
    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void SelectionBar_IsVisible(string house)
    {
        var p = Palette(house);
        double opacity = HousePalettes.CompletedOrderOpacity;

        AssertContrast(3,
            ColorContrast.Blend(p.AccentGold, p.BackgroundCard, opacity),
            ColorContrast.Blend(p.BackgroundDark, p.BackgroundCard, opacity));
    }

    public static TheoryData<string, string> BackgroundCases => EveryTheme("page", "carte", "sélection");

    private static string Background(HousePalette p, string place) => place switch
    {
        "page" => p.BackgroundDark,
        "carte" => p.BackgroundCard,
        "sélection" => p.ButtonBackground,
        _ => throw new ArgumentOutOfRangeException(nameof(place), place, "Fond inconnu")
    };

    [Theory]
    [MemberData(nameof(BackgroundCases))]
    public void PrimaryText_IsReadable(string house, string place)
    {
        var p = Palette(house);

        AssertContrast(4.5, p.TextPrimary, Background(p, place));
    }

    [Theory]
    [MemberData(nameof(BackgroundCases))]
    public void SecondaryText_IsReadable(string house, string place)
    {
        var p = Palette(house);

        AssertContrast(4.5, p.TextSecondary, Background(p, place));
    }

    [Theory]
    [MemberData(nameof(BackgroundCases))]
    public void AccentText_IsReadable(string house, string place)
    {
        var p = Palette(house);

        AssertContrast(4.5, p.AccentGold, Background(p, place));
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void DangerOnPage_IsReadable(string house) =>
        AssertContrast(4.5, HousePalettes.Danger, Palette(house).BackgroundDark);

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void DangerOnCard_IsReadable(string house) =>
        AssertContrast(4.5, HousePalettes.Danger, Palette(house).BackgroundCard);

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void ButtonText_IsReadable(string house)
    {
        var p = Palette(house);

        AssertContrast(4.5, p.ButtonText, p.ButtonBackground);
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void HoveredButtonText_IsReadable(string house)
    {
        var p = Palette(house);

        AssertContrast(4.5, p.ButtonText, p.ButtonBackgroundHover);
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void ProgressBar_IsVisible(string house)
    {
        var p = Palette(house);

        AssertContrast(3, p.AccentGold, p.BorderColor);
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void ButtonOutline_IsVisible(string house)
    {
        var p = Palette(house);

        AssertContrast(3, ColorContrast.Blend("#FFFFFF", p.BackgroundCard, 0.4), p.BackgroundCard);
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void CompletedOrderText_IsReadable(string house)
    {
        var p = Palette(house);

        AssertContrast(4.5,
            ColorContrast.Blend(p.TextSecondary, p.BackgroundCard, HousePalettes.CompletedOrderOpacity),
            p.BackgroundCard);
    }
}
