using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Soundboard.Themes;

/// <summary>Schaltet die Windows-Titelleiste in den dunklen Modus (Windows 10 20H1+ / Windows 11).</summary>
public static class DarkTitleBar
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    /// <summary>Windows 11: abgerundete Ecken auch bei eigener Titelleiste (WindowChrome). Ältere Windows ignorieren das.</summary>
    public static void RoundCorners(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int round = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        }
        catch { }
    }

    /// <param name="captionColor">false bei durchscheinenden Fenstern: Eine feste Titelleistenfarbe malt Windows sonst über den
    /// ganzen (ausgedehnten) Rahmen, und das Fenster wird schwarz statt durchscheinend.</param>
    public static void Apply(Window window, bool captionColor = true)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int on = 1;
            if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));

            if (!captionColor) return;

            // Windows 11: Titelleiste exakt in der Hintergrundfarbe des Designs (Format 0x00BBGGRR).
            var bg = ThemeManager.BackgroundColor;
            int caption = bg.R | (bg.G << 8) | (bg.B << 16);
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        }
        catch
        {
            // Ältere Windows-Versionen: helle Titelleiste, sonst keine Auswirkung.
        }
    }
}
