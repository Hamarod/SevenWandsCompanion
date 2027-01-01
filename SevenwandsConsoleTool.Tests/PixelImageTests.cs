namespace SevenwandsConsoleTool.Tests;

/// <summary>Préparation des images avant lecture : découpe, agrandissement, texte clair en noir.</summary>
public sealed class PixelImageTests
{
    private static PixelImage Gray(int width, int height, params byte[] levels) =>
        new(width, height, levels.SelectMany(l => new byte[] { l, l, l, 255 }).ToArray());

    private static byte[] Levels(PixelImage image) => image.Bgra.Where((_, i) => i % 4 == 0).ToArray();

    // Un trait de texte de 2 pixels au milieu d'un décor uni.
    private static byte[] Stroke(byte background, byte text, TextFilter filter)
    {
        var levels = Enumerable.Repeat(background, 40).ToArray();
        levels[19] = levels[20] = text;
        return Levels(Gray(40, 1, levels).ToDarkText(scale: 1, filter));
    }

    // Le jeu écrit en gris clair sur décor sombre comme en blanc sur décor clair.
    [Theory]
    [InlineData(40, 150)]
    [InlineData(200, 255)]
    public void LocalContrast_DarkensTextLighterThanItsSurroundings(byte background, byte text)
    {
        var result = Stroke(background, text, TextFilter.LocalContrast);

        Assert.True(result[19] < 180, $"le trait doit ressortir : {result[19]}");
        Assert.Equal(255, result[0]);
        Assert.Equal(255, result[10]);
    }

    [Fact]
    public void Inverted_TurnsLightIntoDark() =>
        Assert.Equal(new byte[] { 0, 255, 105 }, Levels(Gray(3, 1, 255, 0, 150).ToDarkText(1, TextFilter.Inverted)));

    [Fact]
    public void ToDarkText_TreatsAColouredPixelAsBackground()
    {
        var red = new PixelImage(1, 1, [0, 0, 255, 255]);

        Assert.Equal(new byte[] { 255 }, Levels(red.ToDarkText(1, TextFilter.Inverted)));
    }

    [Fact]
    public void ToDarkText_Enlarges()
    {
        var result = Gray(2, 1, 255, 0).ToDarkText(scale: 3, TextFilter.Inverted);

        Assert.Equal((6, 3), (result.Width, result.Height));
        Assert.Equal(0, Levels(result)[0]);
        Assert.Equal(255, Levels(result)[5]);
    }

    [Fact]
    public void Crop_ExtractsTheRequestedPixels()
    {
        var crop = Gray(3, 2, 1, 2, 3, 4, 5, 6).Crop(new ScreenZone(1, 1, 2, 1));

        Assert.Equal(new byte[] { 5, 6 }, Levels(crop));
        Assert.Equal(new ScreenZone(1, 1, 2, 1), crop.SourceArea);
    }

    [Fact]
    public void Constructor_RejectsAWrongBufferSize() =>
        Assert.Throws<ArgumentException>(() => new PixelImage(2, 2, new byte[4]));

    [Fact]
    public void Clamp_KeepsTheZoneInsideTheScreen() =>
        Assert.Equal(new ScreenZone(0, 10, 90, 90), new ScreenZone(-10, 10, 100, 100).Clamp(new ScreenZone(0, 0, 200, 100)));
}
