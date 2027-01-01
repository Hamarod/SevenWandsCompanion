namespace SevenwandsConsoleTool.Tests;

/// <summary>Rapprochement entre le nom lu à l'écran et les ressources connues.</summary>
public sealed class ResourceNameMatcherTests
{
    private static readonly ResourceNameMatcher Matcher = new(
    [
        (1, "Baie de mandragore"),
        (2, "Baie de luminelle"),
        (3, "Cognac de mandragore"),
        (4, "Feu fort"),
        (5, "Feu faible"),
    ]);

    [Theory]
    [InlineData("Baies de Mandragore", 1)]
    [InlineData("Baies de Mandra", 1)]
    [InlineData("Baie de lumine11e", 2)]
    [InlineData("Feu fort", 4)]
    public void Match_FindsTheResource(string read, int expected) => Assert.Equal(expected, Matcher.Match(read)?.Id);

    [Theory]
    [InlineData("")]
    [InlineData("Baies de | dra")]
    [InlineData("Baie de")]
    [InlineData("Inventaire")]
    public void Match_RejectsUncertainReadings(string read) => Assert.Null(Matcher.Match(read));

    [Fact]
    public void Match_RejectsTwoResourcesWithTheSameName()
    {
        var matcher = new ResourceNameMatcher([(1, "Baie"), (2, "Baies")]);

        Assert.Null(matcher.Match("Baie"));
    }

    [Fact]
    public void BestOf_KeepsTheClearestLine() =>
        Assert.Equal(1, Matcher.BestOf(["|||", "Baies de Mandra", "Baies de Mandragore"])?.Id);

    [Fact]
    public void LooksLikePartOf_AcceptsAReadingWithMissingLetters() =>
        Assert.True(Matcher.LooksLikePartOf("Baies de | dra", 1));

    [Theory]
    [InlineData("Baies de sorbier", 1)]
    [InlineData("Baie de", 1)]
    [InlineData("Inventaire", 1)]
    [InlineData("Baie de mandragore", 999)]
    public void LooksLikePartOf_RejectsOtherTexts(string read, int id) =>
        Assert.False(Matcher.LooksLikePartOf(read, id));

    // Une ressource absente de la liste ne doit pas être prise pour une voisine.
    [Fact]
    public void Match_RejectsAnotherNameThatOnlyLooksAlike()
    {
        var matcher = new ResourceNameMatcher([(1, "Poudre de clairlune")]);

        Assert.Null(matcher.Match("Mousse de clairlune"));
    }

    [Fact]
    public void Update_ReplacesTheKnownResources()
    {
        var matcher = new ResourceNameMatcher([(1, "Feu fort")]);

        matcher.Update([(2, "Baie de sorbier")]);

        Assert.Null(matcher.Match("Feu fort"));
        Assert.Equal(2, matcher.Match("Baies de sorbier")?.Id);
    }
}
