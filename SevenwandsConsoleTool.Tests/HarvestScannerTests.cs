using System.Text.Json;

namespace SevenwandsConsoleTool.Tests;

/// <summary>Repérage des deux zones de l'écran, puis leur lecture, avec un écran simulé.</summary>
public sealed class HarvestScannerTests
{
    private static readonly ResourceNameMatcher Matcher = new([(1, "Baie de mandragore")]);

    // Écran simulé : chaque capture retient sa zone, la « lecture » renvoie les textes placés dedans.
    private sealed class FakeScreen(params (string Text, ScreenZone Box)[] texts) : IScreenTextReader
    {
        private ScreenZone _captured = new(0, 0, 1, 1);

        public ScreenZone Bounds => new(0, 0, 1920, 1080);
        public ScreenZone PrimaryScreen => Bounds;

        public PixelImage Capture(ScreenZone zone)
        {
            _captured = zone;
            return new PixelImage(zone.Width, zone.Height, new byte[zone.Width * zone.Height * 4], zone.X, zone.Y);
        }

        public Task<IReadOnlyList<OcrTextLine>> RecognizeAsync(PixelImage image)
        {
            // L'image reçue est une découpe, agrandie, de la dernière capture : son origine le dit.
            var area = image.SourceArea;
            double scale = (double)image.Width / area.Width;
            IReadOnlyList<OcrTextLine> lines = texts
                .Where(t => area.Contains(t.Box))
                .Select(t => new OcrTextLine(t.Text, new ScreenZone(
                    (int)((t.Box.X - area.X) * scale), (int)((t.Box.Y - area.Y) * scale),
                    (int)(t.Box.Width * scale), (int)(t.Box.Height * scale))))
                .ToList();
            return Task.FromResult(lines);
        }
    }

    private static readonly ScreenZone AddedBox = new(990, 400, 40, 14);
    private static readonly ScreenZone LabelBox = new(905, 690, 140, 16);

    [Fact]
    public async Task Calibrate_FindsBothZones()
    {
        var screen = new FakeScreen(("Ajouté", AddedBox), ("Baies de Mandragore", LabelBox));

        var zones = await new HarvestScanner(screen, Matcher).CalibrateAsync();

        Assert.NotNull(zones);
        Assert.True(zones.Popup.Contains(AddedBox));
        Assert.True(zones.Popup.Contains(new ScreenZone(920, 402, 20, 12)), "la quantité, à gauche, doit être dans la zone");
        Assert.True(zones.Name.Contains(LabelBox));
        Assert.True(zones.Name.Width >= 2 * LabelBox.Width, "un nom plus long doit tenir dans la zone");
    }

    [Fact]
    public async Task Calibrate_NeedsAPopup() =>
        Assert.Null(await new HarvestScanner(new FakeScreen(("Baies de Mandragore", LabelBox)), Matcher).CalibrateAsync());

    [Fact]
    public async Task Calibrate_IgnoresANameThatIsNotUnderThePopup()
    {
        var screen = new FakeScreen(("Ajouté", AddedBox), ("Baies de Mandragore", new ScreenZone(100, 900, 140, 16)));

        Assert.Null(await new HarvestScanner(screen, Matcher).CalibrateAsync());
    }

    // Positions relevées sur une capture plein écran du jeu, ramenées à 1125 lignes : la quantité
    // et le mot « Ajouté » de l'encart, puis le nom sous le cercle (large, pour un nom long).
    [Theory]
    [InlineData(0, 0, 2000, 1125)]
    [InlineData(0, 0, 2560, 1440)]
    [InlineData(-1920, 357, 1920, 1080)]
    public void DefaultZones_CoverTheGameTexts(int x, int y, int width, int height)
    {
        var screen = new ScreenZone(x, y, width, height);
        double unit = height / 1125.0;
        ScreenZone At(int fromCenter, int top, int w, int h) => new(
            screen.CenterX + (int)(fromCenter * unit), y + (int)(top * unit), (int)(w * unit), (int)(h * unit));

        var zones = HarvestZones.ForGameScreen(screen);

        Assert.True(zones.Popup.Contains(At(-42, 812, 84, 16)));
        Assert.True(zones.Name.Contains(At(-100, 1041, 200, 14)));
        Assert.True(screen.Contains(zones.Popup) && screen.Contains(zones.Name));
    }

    // L'application enregistre les zones repérées au format JSON.
    [Fact]
    public void Zones_SurviveBeingSaved()
    {
        var zones = new HarvestZones(new ScreenZone(-800, 682, 350, 32), new ScreenZone(890, 386, 160, 42));

        Assert.Equal(zones, JsonSerializer.Deserialize<HarvestZones>(JsonSerializer.Serialize(zones)));
    }

    [Fact]
    public async Task Read_ReturnsTheTextOfEachZone()
    {
        var screen = new FakeScreen(("Ajouté", AddedBox), ("Baies de Mandragore", LabelBox));
        var zones = new HarvestZones(new ScreenZone(800, 682, 350, 32), new ScreenZone(890, 386, 160, 42));

        var reading = await new HarvestScanner(screen, Matcher).ReadAsync(zones);

        Assert.Equal(["Baies de Mandragore"], reading.Name);
        Assert.Equal(["Ajouté"], reading.Popup);
    }
}
