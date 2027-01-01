using System.Globalization;

namespace SevenwandsConsoleTool.Tests;

/// <summary>Contrastes WCAG 2.2 : calcul et correction d'une couleur.</summary>
public sealed class ColorContrastTests
{
    [Theory]
    [InlineData("#000000", "#FFFFFF", "21.00")]
    [InlineData("#777777", "#FFFFFF", "4.48")] // gris de référence
    public void Ratio_MatchesTheReferenceValues(string first, string second, string expected) =>
        Assert.Equal(expected, ColorContrast.Ratio(first, second).ToString("F2", CultureInfo.InvariantCulture));

    [Fact]
    public void Ratio_DoesNotDependOnTheOrder() =>
        Assert.Equal(ColorContrast.Ratio("#000000", "#FFFFFF"), ColorContrast.Ratio("#FFFFFF", "#000000"));

    [Fact]
    public void Blend_MixesHalfway() =>
        Assert.Equal("#808080", ColorContrast.Blend("#FFFFFF", "#000000", 0.5));

    [Fact]
    public void Readable_KeepsAReadableColor() =>
        Assert.Equal("#FFD700", ColorContrast.Readable("#FFD700", "#252836"));

    [Fact]
    public void Readable_LightensADarkColor()
    {
        string readable = ColorContrast.Readable("#DC143C", "#1E2A3A");

        Assert.True(ColorContrast.Ratio(readable, "#1E2A3A") >= 4.5);
    }

    [Theory]
    [InlineData("rouge")]
    [InlineData(null)]
    public void Readable_FallsBackToWhite(string? color) =>
        Assert.Equal("#FFFFFF", ColorContrast.Readable(color, "#252836"));
}
