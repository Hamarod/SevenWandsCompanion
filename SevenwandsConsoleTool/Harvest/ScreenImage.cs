namespace SevenwandsConsoleTool;

/// <summary>Rectangle en pixels, dans le repère de l'écran (ou d'une image lue).</summary>
public readonly record struct ScreenZone(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public int CenterX => X + Width / 2;

    public bool Contains(ScreenZone other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>Partie de la zone située dans <paramref name="bounds"/>.</summary>
    public ScreenZone Clamp(ScreenZone bounds)
    {
        int x = Math.Max(X, bounds.X);
        int y = Math.Max(Y, bounds.Y);
        return new ScreenZone(x, y,
            Math.Max(Math.Min(Right, bounds.Right) - x, 0),
            Math.Max(Math.Min(Bottom, bounds.Bottom) - y, 0));
    }
}

/// <summary>Image BGRA (4 octets par pixel) accompagnée de la zone d'écran qu'elle représente.</summary>
public sealed class PixelImage
{
    private const int BytesPerPixel = 4;

    public int Width { get; }
    public int Height { get; }
    public byte[] Bgra { get; }

    /// <summary>Zone d'écran d'origine ; reste la même après un agrandissement.</summary>
    public ScreenZone SourceArea { get; }

    public PixelImage(int width, int height, byte[] bgra, int originX = 0, int originY = 0)
        : this(width, height, bgra, new ScreenZone(originX, originY, width, height))
    {
    }

    private PixelImage(int width, int height, byte[] bgra, ScreenZone sourceArea)
    {
        if (width <= 0 || height <= 0 || bgra.Length != width * height * BytesPerPixel)
            throw new ArgumentException($"Image {width}x{height} incohérente avec {bgra.Length} octets.", nameof(bgra));

        Width = width;
        Height = height;
        Bgra = bgra;
        SourceArea = sourceArea;
    }

    /// <summary>Découpe la partie correspondant à <paramref name="zone"/> (repère de l'écran).</summary>
    public PixelImage Crop(ScreenZone zone)
    {
        var area = zone.Clamp(SourceArea);
        var pixels = new byte[area.Width * area.Height * BytesPerPixel];
        int rowLength = area.Width * BytesPerPixel;
        for (int row = 0; row < area.Height; row++)
        {
            int source = ((area.Y - SourceArea.Y + row) * Width + area.X - SourceArea.X) * BytesPerPixel;
            Buffer.BlockCopy(Bgra, source, pixels, row * rowLength, rowLength);
        }
        return new PixelImage(area.Width, area.Height, pixels, area);
    }

    // Demi-côté (en pixels d'origine) du voisinage auquel chaque point est comparé.
    private const int NeighbourhoodRadius = 8;
    private const float ContrastGain = 2f;

    /// <summary>
    /// Agrandit l'image et rend le texte clair du jeu en sombre sur fond blanc, ce que la
    /// reconnaissance de texte de Windows lit le mieux.
    /// </summary>
    public PixelImage ToDarkText(int scale, TextFilter filter)
    {
        int width = Width * scale;
        int height = Height * scale;
        var light = Enlarge(scale, width, height);
        var sums = filter == TextFilter.LocalContrast ? SumTable(light, width, height) : null;

        var output = new byte[width * height * BytesPerPixel];
        int radius = NeighbourhoodRadius * scale;
        for (int y = 0; y < height; y++)
        {
            int top = Math.Max(y - radius, 0);
            int bottom = Math.Min(y + radius + 1, height);
            for (int x = 0; x < width; x++)
            {
                float value = light[y * width + x];
                if (sums is not null)
                {
                    // Seul ce qui est plus clair que son voisinage reste : le décor disparaît,
                    // qu'il soit sombre ou clair.
                    int left = Math.Max(x - radius, 0);
                    int right = Math.Min(x + radius + 1, width);
                    long sum = sums[bottom * (width + 1) + right] - sums[top * (width + 1) + right]
                        - sums[bottom * (width + 1) + left] + sums[top * (width + 1) + left];
                    float mean = (float)sum / ((right - left) * (bottom - top));
                    value = Math.Clamp((value - mean) * ContrastGain, 0, 255);
                }

                int p = (y * width + x) * BytesPerPixel;
                output[p] = output[p + 1] = output[p + 2] = (byte)(255 - (int)value);
                output[p + 3] = 255;
            }
        }
        return new PixelImage(width, height, output, SourceArea);
    }

    // Agrandissement bilinéaire de la composante la plus faible de chaque pixel, qui distingue le
    // blanc et le gris des couleurs vives.
    private byte[] Enlarge(int scale, int width, int height)
    {
        var gray = new byte[Width * Height];
        for (int i = 0; i < gray.Length; i++)
        {
            int p = i * BytesPerPixel;
            gray[i] = Math.Min(Bgra[p], Math.Min(Bgra[p + 1], Bgra[p + 2]));
        }

        var enlarged = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            float sy = Math.Clamp((y + 0.5f) / scale - 0.5f, 0, Height - 1);
            int y0 = (int)sy;
            int y1 = Math.Min(y0 + 1, Height - 1);
            float fy = sy - y0;
            for (int x = 0; x < width; x++)
            {
                float sx = Math.Clamp((x + 0.5f) / scale - 0.5f, 0, Width - 1);
                int x0 = (int)sx;
                int x1 = Math.Min(x0 + 1, Width - 1);
                float fx = sx - x0;

                float above = gray[y0 * Width + x0] * (1 - fx) + gray[y0 * Width + x1] * fx;
                float below = gray[y1 * Width + x0] * (1 - fx) + gray[y1 * Width + x1] * fx;
                enlarged[y * width + x] = (byte)(above * (1 - fy) + below * fy + 0.5f);
            }
        }
        return enlarged;
    }

    // Sommes cumulées : la moyenne de n'importe quel rectangle se calcule alors en temps constant.
    private static long[] SumTable(byte[] values, int width, int height)
    {
        var sums = new long[(width + 1) * (height + 1)];
        for (int y = 0; y < height; y++)
        {
            long row = 0;
            for (int x = 0; x < width; x++)
            {
                row += values[y * width + x];
                sums[(y + 1) * (width + 1) + x + 1] = sums[y * (width + 1) + x + 1] + row;
            }
        }
        return sums;
    }
}

/// <summary>Préparation d'une image avant la reconnaissance de texte.</summary>
public enum TextFilter
{
    /// <summary>Ne garde que ce qui est plus clair que son voisinage.</summary>
    LocalContrast,

    /// <summary>Image en gris, clair et sombre échangés.</summary>
    Inverted,
}

/// <summary>Ligne de texte reconnue, avec son rectangle dans l'image lue.</summary>
public sealed record OcrTextLine(string Text, ScreenZone Box);

/// <summary>Capture de l'écran et reconnaissance de texte, fournies par la plateforme.</summary>
public interface IScreenTextReader
{
    /// <summary>Étendue de l'écran capturable.</summary>
    ScreenZone Bounds { get; }

    /// <summary>Écran principal, où le jeu est attendu par défaut.</summary>
    ScreenZone PrimaryScreen { get; }

    PixelImage Capture(ScreenZone zone);

    Task<IReadOnlyList<OcrTextLine>> RecognizeAsync(PixelImage image);
}
