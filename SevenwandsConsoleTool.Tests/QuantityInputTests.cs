namespace SevenwandsConsoleTool.Tests;

/// <summary>Quantité saisie après un clic sur + ou − (vide = 1).</summary>
public sealed class QuantityInputTests
{
    [Theory]
    [InlineData("", 1)]
    [InlineData("   ", 1)]
    [InlineData("25", 25)]
    [InlineData(" 25 ", 25)]
    [InlineData("1 500", 1500)]
    [InlineData("1\u00a0500", 1500)] // espace insécable
    [InlineData("1000000", 1_000_000)]
    public void TryParse_ReadsTheQuantity(string text, int expected)
    {
        Assert.True(QuantityInput.TryParse(text, out int quantity));
        Assert.Equal(expected, quantity);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("+3")]
    [InlineData("2,5")]
    [InlineData("2.5")]
    [InlineData("abc")]
    [InlineData("1000001")]
    [InlineData("99999999999999999999")]
    public void TryParse_RejectsInvalidInput(string text) =>
        Assert.False(QuantityInput.TryParse(text, out _));
}
