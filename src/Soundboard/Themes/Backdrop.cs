using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Soundboard.Models;

namespace Soundboard.Themes;

/// <summary>
/// Durchscheinender Fensterhintergrund über das Windows-11-Backdrop (wie Windhawk „Translucent Windows“):
/// Acrylic = unscharf, was hinter dem Fenster liegt; Mica = dezent das Hintergrundbild.
/// WPF zeichnet dafür selbst nichts Deckendes, nur eine dunkle Tönung (Tint) darüber, damit Text lesbar bleibt.
/// Braucht Windows 11 22H2 (Build 22621) oder neuer, sonst bleibt das Fenster deckend.
/// </summary>
public static class Backdrop
{
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2;      // Mica
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic
    private const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Windows 11 22H2+: nur dort gibt es Acrylic/Mica per DWM.</summary>
    public static bool IsSupported { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);

    /// <summary>Gewählte Art, gilt für alle Fenster der App. Nur das Design „Acrylic“ nutzt Glas, alle anderen sind deckend
    /// (siehe MainWindow-Konstruktor).</summary>
    public static WindowBackdrop Kind { get; set; } = WindowBackdrop.Acrylic;

    /// <summary>Wie stark der durchscheinende Hintergrund abgedunkelt wird (0.2 bis 0.95).</summary>
    public static double Tint { get; set; } = 0.65;

    /// <summary>true, wenn gerade wirklich durchscheinend gezeichnet wird.</summary>
    public static bool IsGlass => IsSupported && Kind != WindowBackdrop.Solid;

    /// <summary>Dunkle, halbtransparente Fläche über dem Backdrop (Farbe wie der deckende Hintergrund des Designs).</summary>
    public static Brush TintBrush()
    {
        var alpha = (byte)Math.Round(Math.Clamp(Tint, 0, 1) * 255);
        var bg = ThemeManager.BackgroundColor;
        var brush = new SolidColorBrush(Color.FromArgb(alpha, bg.R, bg.G, bg.B));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Wendet die aktuelle Einstellung auf ein Fenster an. Aufrufen ab SourceInitialized.
    /// extendFrame: bei Fenstern mit normaler Windows-Titelleiste (Dialoge) den Rahmen über das ganze Fenster ziehen.
    /// Beim Hauptfenster übernimmt das WindowChrome (GlassFrameThickness -1).
    /// </summary>
    public static void Apply(Window window, bool extendFrame = true)
    {
        DarkTitleBar.Apply(window); // dunkler Modus: Acrylic/Mica werden dann dunkel getönt

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        bool glass = IsGlass;

        try
        {
            // WPF füllt das Fenster sonst selbst schwarz/weiß und verdeckt das Backdrop.
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
                target.BackgroundColor = glass ? Colors.Transparent : ThemeManager.BackgroundColor;

            if (extendFrame)
            {
                var margins = glass ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 } : new Margins();
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }

            if (IsSupported)
            {
                int type = !glass ? DWMSBT_NONE : Kind == WindowBackdrop.Mica ? DWMSBT_MAINWINDOW : DWMSBT_TRANSIENTWINDOW;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));
            }

            // DarkTitleBar färbt die Titelleiste deckend ein; bei Glas soll sie mit durchscheinen.
            if (glass)
            {
                int color = DWMWA_COLOR_DEFAULT;
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref color, sizeof(int));
            }
        }
        catch
        {
            glass = false; // ältere Windows-Versionen: einfach deckend
        }

        window.Background = glass ? TintBrush() : (Brush)window.FindResource("BgBrush");
    }
}
