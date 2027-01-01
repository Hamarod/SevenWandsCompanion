namespace SevenwandsConsoleTool;

/// <summary>Les deux zones de l'écran à surveiller.</summary>
public sealed record HarvestZones(ScreenZone Name, ScreenZone Popup)
{
    // Hauteur de la capture de référence, sur laquelle les positions ci-dessous ont été relevées.
    private const double ReferenceHeight = 1125;

    /// <summary>
    /// Zones d'un jeu occupant tout l'écran : l'encart et le nom y sont centrés, à une hauteur
    /// proportionnelle à celle de l'écran.
    /// </summary>
    public static HarvestZones ForGameScreen(ScreenZone screen)
    {
        double unit = screen.Height / ReferenceHeight;
        ScreenZone Centred(int top, int width, int height) => new(
            screen.CenterX - (int)(width * unit / 2), screen.Y + (int)(top * unit),
            (int)(width * unit), (int)(height * unit));

        return new HarvestZones(
            Name: Centred(1033, 320, 30).Clamp(screen),
            Popup: Centred(799, 140, 40).Clamp(screen));
    }
}

/// <summary>Textes lus dans les deux zones à un instant donné.</summary>
public sealed record HarvestReading(IReadOnlyList<string> Name, IReadOnlyList<string> Popup);

/// <summary>Repère les zones de récolte sur l'écran et les lit.</summary>
public sealed class HarvestScanner(IScreenTextReader reader, ResourceNameMatcher matcher)
{
    // Préparations essayées dans l'ordre : la première suffit sur la plupart des décors.
    private static readonly TextFilter[] Filters = [TextFilter.LocalContrast, TextFilter.Inverted];

    private const int NameScale = 3;
    private const int PopupScale = 4;
    private const int SearchScale = 2;
    private const int TileSize = 1000;
    private const int TileOverlap = 200;

    // Au-delà, la reconnaissance de texte de Windows peut refuser l'image.
    private const int MaxOcrSide = 2600;

    public async Task<HarvestReading> ReadAsync(HarvestZones zones)
    {
        var name = await ReadZoneAsync(zones.Name, NameScale, lines => matcher.BestOf(lines) is not null);
        var popup = await ReadZoneAsync(zones.Popup, PopupScale, lines =>
        {
            // La quantité vaut la peine d'essayer la seconde préparation.
            string text = string.Join(' ', lines);
            return HarvestText.IsAddedPopup(text) && HarvestText.TryReadQuantity(text) is not null;
        });
        return new HarvestReading(name, popup);
    }

    /// <summary>
    /// Cherche, sur une même capture, l'encart « Ajouté » puis le nom d'une ressource en dessous.
    /// Renvoie null si les deux ne sont pas visibles.
    /// </summary>
    public async Task<HarvestZones?> CalibrateAsync()
    {
        var screen = reader.Capture(reader.Bounds);

        foreach (var filter in Filters)
        {
            foreach (var tile in Tiles(screen.SourceArea))
            {
                var lines = await reader.RecognizeAsync(screen.Crop(tile).ToDarkText(SearchScale, filter));

                foreach (var line in lines.Where(l => HarvestText.IsAddedPopup(l.Text)))
                {
                    var added = ToScreen(line.Box, tile, SearchScale);
                    if (await FindNameUnderAsync(screen, added) is ScreenZone name)
                        return BuildZones(added, name, screen.SourceArea);
                }
            }
        }
        return null;
    }

    private async Task<IReadOnlyList<string>> ReadZoneAsync(
        ScreenZone zone, int scale, Func<IReadOnlyList<string>, bool> isGoodEnough)
    {
        var image = reader.Capture(zone);
        IReadOnlyList<string> fallback = [];
        foreach (var filter in Filters)
        {
            var lines = (await reader.RecognizeAsync(image.ToDarkText(scale, filter)))
                .Select(l => l.Text)
                .ToList();
            if (isGoodEnough(lines)) return lines;

            // À défaut, garder la lecture qui a au moins vu l'encart, sinon la première non vide.
            if (fallback.Count == 0 || HarvestText.IsAddedPopup(string.Join(' ', lines))) fallback = lines;
        }
        return fallback;
    }

    private async Task<ScreenZone?> FindNameUnderAsync(PixelImage screen, ScreenZone added)
    {
        // La hauteur du texte sert d'unité : elle suit la résolution et la taille de l'interface.
        int unit = Math.Max(added.Height, 1);
        var search = new ScreenZone(added.CenterX - 15 * unit, added.Bottom, 28 * unit, 40 * unit)
            .Clamp(screen.SourceArea);
        if (search.Width == 0 || search.Height == 0) return null;

        int scale = Math.Clamp(MaxOcrSide / Math.Max(search.Width, search.Height), 1, NameScale);
        var crop = screen.Crop(search);
        foreach (var filter in Filters)
        {
            var lines = await reader.RecognizeAsync(crop.ToDarkText(scale, filter));
            var best = lines
                .Select(l => (l.Box, Match: matcher.Match(l.Text)))
                .Where(l => l.Match is not null)
                .OrderByDescending(l => l.Match!.Score)
                .FirstOrDefault();
            if (best.Match is not null) return ToScreen(best.Box, search, scale);
        }
        return null;
    }

    private static HarvestZones BuildZones(ScreenZone added, ScreenZone name, ScreenZone bounds)
    {
        int unit = Math.Max(added.Height, 1);

        // La quantité (« 1x ») est à gauche du mot « Ajouté ».
        var popup = new ScreenZone(added.X - 7 * unit, added.Y - unit, added.Width + 8 * unit, 3 * unit);

        // Les noms varient en longueur et sont centrés : large de part et d'autre.
        int width = Math.Max(name.Width * 2, 24 * unit);
        var label = new ScreenZone(name.CenterX - width / 2, name.Y - name.Height / 2, width, name.Height * 2);

        return new HarvestZones(label.Clamp(bounds), popup.Clamp(bounds));
    }

    private static ScreenZone ToScreen(ScreenZone box, ScreenZone area, int scale) =>
        new(area.X + box.X / scale, area.Y + box.Y / scale, box.Width / scale, box.Height / scale);

    // Découpe l'écran en tuiles qui se chevauchent, celles du centre en premier.
    private static IEnumerable<ScreenZone> Tiles(ScreenZone area)
    {
        var tiles = new List<ScreenZone>();
        int step = TileSize - TileOverlap;
        for (int y = area.Y; y == area.Y || y + TileOverlap < area.Bottom; y += step)
        {
            for (int x = area.X; x == area.X || x + TileOverlap < area.Right; x += step)
                tiles.Add(new ScreenZone(x, y, TileSize, TileSize).Clamp(area));
        }

        long centerX = area.CenterX;
        long centerY = area.Y + area.Height / 2;
        return tiles.OrderBy(t =>
        {
            long dx = t.CenterX - centerX;
            long dy = t.Y + t.Height / 2 - centerY;
            return dx * dx + dy * dy;
        });
    }
}
