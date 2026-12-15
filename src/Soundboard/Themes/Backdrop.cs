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
/// Am besten ab Windows 11 22H2 (Build 22621); ältere Versionen ab Windows 10 1803 bekommen eine einfache Unschärfe.
/// </summary>
public static class Backdrop
{
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2;      // Mica
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    /// <summary>Was beim letzten Anwenden passiert ist (für die Fehlersuche, steht im Einstellungsfenster).</summary>
    public static string LastDiagnostics { get; private set; } = "";

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // Akzent-Richtlinie (undokumentiert, seit Windows 10 stabil): unscharfer Hintergrund ohne DWM-Backdrop
    private const int DWMWA_MICA_EFFECT = 1029;
    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_DISABLED = 0;
    private const int ACCENT_ENABLE_BLURBEHIND = 3;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy { public int AccentState, AccentFlags, GradientColor, AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    private static void SetAccent(IntPtr hwnd, int state)
    {
        // Fast durchsichtige Grundfarbe (AABBGGRR); die eigentliche Abdunkelung zeichnet WPF (TintBrush).
        // Alpha 0 meiden: dann zeichnet Windows die Fläche bei manchen Versionen deckend.
        var accent = new AccentPolicy { AccentState = state, AccentFlags = 2, GradientColor = 0x01000000 };
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>Windows 11 22H2+ (Build 22621): offizielles Acrylic/Mica per DWMWA_SYSTEMBACKDROP_TYPE.</summary>
    public static bool HasSystemBackdrop { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);

    /// <summary>Windows 11 21H2 (Build 22000): Mica nur über das alte, undokumentierte Attribut 1029.</summary>
    private static bool IsWindows11 { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>
    /// Durchscheinend geht ab Windows 10 1803 (Build 17134). Vor Windows 11 22H2 über die Akzent-Richtlinie
    /// (SetWindowCompositionAttribute), die auch Windhawk-Mods und Taskleisten-Tools nutzen.
    /// </summary>
    public static bool IsSupported { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134);

    /// <summary>
    /// false, wenn in Windows „Transparenzeffekte“ ausgeschaltet sind (Einstellungen › Personalisierung › Farben,
    /// auch der Energiesparmodus schaltet sie ab). Dann zeichnet Windows Acrylic/Mica deckend.
    /// </summary>
    public static bool TransparencyEnabled
    {
        get
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("EnableTransparency") is not int value || value != 0;
            }
            catch
            {
                return true;
            }
        }
    }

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
        bool glass = IsGlass;
        // Dunkler Modus: Acrylic/Mica werden dann dunkel getönt. Bei Glas keine feste Titelleistenfarbe setzen, die
        // überdeckt sonst den ganzen ausgedehnten Rahmen (Fenster wird schwarz).
        DarkTitleBar.Apply(window, captionColor: !glass);

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var log = new System.Text.StringBuilder();
        log.Append($"Windows-Build {Environment.OSVersion.Version.Build}");
        log.Append($" · Transparenzeffekte {(TransparencyEnabled ? "an" : "aus")}");
        log.Append($" · Grafik-Stufe {System.Windows.Media.RenderCapability.Tier >> 16}");
        log.Append($" · Art {(glass ? Kind.ToString() : "deckend")}");

        try
        {
            // WPF füllt das Fenster sonst selbst schwarz/weiß und verdeckt das Backdrop.
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
                target.BackgroundColor = glass ? Colors.Transparent : ThemeManager.BackgroundColor;

            // Ohne über das ganze Fenster ausgedehnten Rahmen zeichnet DWM das Backdrop nur in der (hier unsichtbaren)
            // Titelleiste. Das Hauptfenster erledigt das über WindowChrome; doppelt schadet nicht.
            if (extendFrame || glass)
            {
                var margins = glass ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 } : new Margins();
                int hr = DwmExtendFrameIntoClientArea(hwnd, ref margins);
                log.Append($" · Rahmen 0x{hr:X8}");
            }

            if (HasSystemBackdrop)
            {
                // Windows 11 22H2+: offizieller Weg
                int type = !glass ? DWMSBT_NONE : Kind == WindowBackdrop.Mica ? DWMSBT_MAINWINDOW : DWMSBT_TRANSIENTWINDOW;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));
                log.Append($" · Backdrop {type} 0x{hr:X8}");
                if (hr != 0 && glass)
                {
                    SetAccent(hwnd, ACCENT_ENABLE_ACRYLICBLURBEHIND); // abgelehnt: auf die Akzent-Richtlinie ausweichen
                    log.Append(" · Akzent");
                }
            }
            else if (IsWindows11 && Kind == WindowBackdrop.Mica)
            {
                // Windows 11 21H2: Mica über das alte Attribut
                int on = glass ? 1 : 0;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_MICA_EFFECT, ref on, sizeof(int));
                log.Append($" · Mica alt 0x{hr:X8}");
            }
            else if (IsSupported)
            {
                // Windows 10 / Windows 11 21H2 (Acrylic): Akzent-Richtlinie. Unter Windows 10 nur einfache Unschärfe,
                // weil Acrylic dort beim Verschieben des Fensters stark ruckelt.
                SetAccent(hwnd, !glass ? ACCENT_DISABLED : IsWindows11 ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_ENABLE_BLURBEHIND);
                log.Append(" · Akzent");
            }

        }
        catch (Exception ex)
        {
            glass = false; // ältere Windows-Versionen: einfach deckend
            log.Append($" · Fehler: {ex.Message}");
        }

        LastDiagnostics = log.ToString();
        window.Background = glass ? TintBrush() : (Brush)window.FindResource("BgBrush");
        if (glass) Guard(window);
    }

    // ---------- Schutz gegen Tools, die das Backdrop überschreiben ----------
    // Programme wie „Mica For Everyone“ setzen mit einer globalen Regel beim Erscheinen eines Fensters eigene
    // DWM-Werte und machen es so schwarz. Darum wird die DWM-Seite nach dem ersten Zeichnen (mehrmals, weil solche
    // Tools verzögert eingreifen) und bei jeder Aktivierung erneut gesetzt.

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> Guarded = new();

    private static void Guard(Window window)
    {
        if (Guarded.TryGetValue(window, out _)) return; // nur einmal pro Fenster
        Guarded.Add(window, new object());

        window.ContentRendered += (_, _) =>
        {
            foreach (var ms in new[] { 250, 1000, 3000 })
                ReapplyLater(window, ms);
        };
        window.Activated += (_, _) =>
        {
            Reapply(window);
            ReapplyLater(window, 250);
        };
    }

    private static void ReapplyLater(Window window, int milliseconds)
    {
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, window.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Reapply(window);
        };
        timer.Start();
    }

    /// <summary>Setzt nur die DWM-Werte erneut (ohne WPF-Hintergrund und Diagnose), solange Glas aktiv ist.</summary>
    private static void Reapply(Window window)
    {
        if (!IsGlass) return;
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        try
        {
            DarkTitleBar.Apply(window, captionColor: false);
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);

            if (HasSystemBackdrop)
            {
                int type = Kind == WindowBackdrop.Mica ? DWMSBT_MAINWINDOW : DWMSBT_TRANSIENTWINDOW;
                if (DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int)) != 0)
                    SetAccent(hwnd, ACCENT_ENABLE_ACRYLICBLURBEHIND);
            }
            else if (IsWindows11 && Kind == WindowBackdrop.Mica)
            {
                int on = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_MICA_EFFECT, ref on, sizeof(int));
            }
            else if (IsSupported)
            {
                SetAccent(hwnd, IsWindows11 ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_ENABLE_BLURBEHIND);
            }
        }
        catch
        {
            // Nur eine Absicherung; schlägt sie fehl, bleibt es beim ersten Anwenden.
        }
    }
}
