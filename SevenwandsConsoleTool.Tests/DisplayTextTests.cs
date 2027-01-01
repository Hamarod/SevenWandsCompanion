namespace SevenwandsConsoleTool.Tests;

public sealed class DisplayTextTests
{
    [Theory]
    [InlineData("24 G / unité · Mini: 18 G · Auberge", "24 G / unité", "Mini: 18 G", "Auberge")]
    [InlineData("24 G / unité · Auberge", "24 G / unité", null, "", "Auberge")]
    [InlineData("", null, " ")]
    public void Dotted_JoinsOnlyNonEmptyParts(string expected, params string?[] parts) =>
        Assert.Equal(expected, DisplayText.Dotted(parts));

    // Nom d'une ligne de liste pour un lecteur d'écran, jamais le nom technique du type.
    public static TheoryData<string, object?, string> AccessibleNameCases => new()
    {
        { "ligne nommée", new { Name = "Alcool de fée" }, "Alcool de fée" },
        { "en-tête sans sa flèche", new { HeaderText = "▶ Balais (12)" }, "Balais (12)" },
        { "en-tête déplié", new { HeaderText = "▼ Balais (12)", Name = "x" }, "Balais (12)" },
        { "commande", new { CustomerName = "Emma Grand" }, "Emma Grand" },
        { "compétence", new { Nom = "Force" }, "Force" },
        { "texte seul", "Aile de fée", "Aile de fée" },
        { "nom vide ignoré", new { Name = " " }, "Élément" },
        { "objet sans nom", new { Quantity = 3 }, "Élément" },
        { "rien", null, "Élément" },
        { "ligne de recette", new { SelectedIngredient = new { Name = "Ortie" } }, "Ortie" },
        { "ligne de recette sans choix", new { SelectedIngredient = (object?)null }, "Élément" },
    };

    [Theory]
    [MemberData(nameof(AccessibleNameCases))]
    public void AccessibleName_NamesTheRow(string situation, object? item, string expected)
    {
        string actual = DisplayText.AccessibleName(item);

        Assert.True(expected == actual, $"{situation} : attendu « {expected} », obtenu « {actual} »");
    }
}
