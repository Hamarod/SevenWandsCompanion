namespace SevenwandsConsoleTool.Tests;

/// <summary>Lecture de l'encart de récolte, avec les approximations de la reconnaissance de texte.</summary>
public sealed class HarvestTextTests
{
    [Theory]
    [InlineData("Ajouté")]
    [InlineData("lx | Ajouté")]
    [InlineData("AJOUTE")]
    [InlineData("1x Ajouté")]
    public void IsAddedPopup_RecognizesThePopup(string text) => Assert.True(HarvestText.IsAddedPopup(text));

    [Theory]
    [InlineData("")]
    [InlineData("Baies de Mandragore")]
    [InlineData("Ajouter au panier")]
    public void IsAddedPopup_IgnoresOtherTexts(string text) => Assert.False(HarvestText.IsAddedPopup(text));

    [Theory]
    [InlineData("1x Ajouté", 1)]
    [InlineData("lx | Ajouté", 1)]
    [InlineData("2x Ajouté", 2)]
    [InlineData("12 x Ajouté", 12)]
    [InlineData("lOx Ajouté", 10)]
    [InlineData("Ajouté", 1)]
    [InlineData("?x Ajouté", 1)]
    [InlineData("0x Ajouté", 1)]
    [InlineData("99999x Ajouté", 1)]
    public void ReadQuantity_FallsBackToOne(string text, int expected) =>
        Assert.Equal(expected, HarvestText.ReadQuantity(text));

    [Fact]
    public void TryReadQuantity_SaysWhenNothingIsReadable()
    {
        Assert.Null(HarvestText.TryReadQuantity("Ajouté"));
        Assert.Equal(1, HarvestText.TryReadQuantity("lx Ajouté"));
    }

    [Fact]
    public void Normalize_DropsAccentsPluralsAndNoise() =>
        Assert.Equal("baie de mandragore", HarvestText.Normalize("  Baies de | Mandragore. "));
}
