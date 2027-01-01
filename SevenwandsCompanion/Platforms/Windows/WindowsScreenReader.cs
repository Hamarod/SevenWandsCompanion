using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using SevenwandsConsoleTool;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SevenwandsCompanion.WinUI;

/// <summary>
/// Capture de l'écran (GDI) et reconnaissance de texte intégrée à Windows. L'écran est seulement
/// lu : rien n'est envoyé au jeu, et aucune image n'est enregistrée ni transmise.
/// </summary>
public sealed class WindowsScreenReader : IScreenTextReader
{
    private OcrEngine? _engine;

    // L'ensemble des écrans branchés.
    public ScreenZone Bounds => new(
        GetSystemMetrics(SmXVirtualScreen), GetSystemMetrics(SmYVirtualScreen),
        GetSystemMetrics(SmCxVirtualScreen), GetSystemMetrics(SmCyVirtualScreen));

    public ScreenZone PrimaryScreen => new(0, 0, GetSystemMetrics(SmCxScreen), GetSystemMetrics(SmCyScreen));

    public PixelImage Capture(ScreenZone zone)
    {
        var pixels = new byte[zone.Width * zone.Height * 4];
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(screen);
            var header = new BitmapInfoHeader
            {
                Size = Marshal.SizeOf<BitmapInfoHeader>(),
                Width = zone.Width,
                Height = -zone.Height, // négatif : première ligne en haut
                Planes = 1,
                BitCount = 32,
            };
            bitmap = CreateDIBSection(screen, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero)
                throw new Win32Exception("Capture d'écran impossible.");

            previous = SelectObject(memory, bitmap);
            if (!BitBlt(memory, 0, 0, zone.Width, zone.Height, screen, zone.X, zone.Y, SrcCopy))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            Marshal.Copy(bits, pixels, 0, pixels.Length);
        }
        finally
        {
            if (previous != IntPtr.Zero) SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
        return new PixelImage(zone.Width, zone.Height, pixels, zone.X, zone.Y);
    }

    public async Task<IReadOnlyList<OcrTextLine>> RecognizeAsync(PixelImage image)
    {
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            image.Bgra.AsBuffer(), BitmapPixelFormat.Bgra8, image.Width, image.Height);
        var result = await Engine.RecognizeAsync(bitmap);

        return result.Lines
            .Where(line => line.Words.Count > 0)
            .Select(line =>
            {
                var boxes = line.Words.Select(w => w.BoundingRect).ToList();
                int x = (int)boxes.Min(b => b.X);
                int y = (int)boxes.Min(b => b.Y);
                int right = (int)boxes.Max(b => b.X + b.Width);
                int bottom = (int)boxes.Max(b => b.Y + b.Height);
                return new OcrTextLine(line.Text, new ScreenZone(x, y, right - x, bottom - y));
            })
            .ToList();
    }

    // Le jeu est en français ; à défaut, la langue de l'utilisateur.
    private OcrEngine Engine => _engine ??=
        OcrEngine.TryCreateFromLanguage(new Language("fr-FR"))
        ?? OcrEngine.TryCreateFromUserProfileLanguages()
        ?? throw new InvalidOperationException(
            "Windows n'a aucune reconnaissance de texte : ajoute le français dans Paramètres > Heure et langue.");

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const int SrcCopy = 0x00CC0020;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(
        IntPtr dc, ref BitmapInfoHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool BitBlt(
        IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int operation);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}
