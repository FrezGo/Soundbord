using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Soundboard.Models;

namespace Soundboard.Themes;

/// <summary>Farben und Formen für die kleine Vorschau eines Designs im Einstellungsfenster.</summary>
public sealed record ThemePreview(
    Color Background, Color Card, Color CardBorder, Color Accent, Color OnAccent,
    Color PlayBackground, Color PlayForeground, Color Title, Color Muted, Color Track,
    double CardRadius, double ButtonRadius, double KeyRadius);

/// <param name="Glass">true: durchscheinender Fensterhintergrund (Acrylic/Mica, Themes/Backdrop.cs).</param>
public sealed record ThemeInfo(string Id, string Name, string Description, string Source, ThemePreview Preview, bool Glass = false);

/// <summary>
/// Verwaltet die Designs. Ein Design ist ein ResourceDictionary unter Themes/ mit denselben Schlüsseln wie Dark.xaml.
/// Es wird beim Start geladen (vor dem ersten Fenster). Ein Wechsel wird gespeichert und wirkt nach einem Neustart,
/// weil Fenster ihre Farben und Formen beim Öffnen fest übernehmen.
/// Neues Design: Dark.xaml kopieren, Werte ändern, hier in <see cref="All"/> eintragen.
/// </summary>
public static class ThemeManager
{
    public const string DefaultId = "dark";
    public const string Material3Id = "material3";

    public static IReadOnlyList<ThemeInfo> All { get; } = new[]
    {
        new ThemeInfo("dark", "Classic",
            "Schwarz und zurückhaltend, mit feinen Linien.",
            "Themes/Dark.xaml",
            new ThemePreview(
                Rgb(0x09, 0x09, 0x0B), Rgb(0x0F, 0x0F, 0x12), Rgb(0x27, 0x27, 0x2A), Rgb(0xFA, 0xFA, 0xFA), Rgb(0x09, 0x09, 0x0B),
                Rgb(0x18, 0x18, 0x1B), Rgb(0xFA, 0xFA, 0xFA), Rgb(0xFA, 0xFA, 0xFA), Rgb(0xA1, 0xA1, 0xAA), Rgb(0x3F, 0x3F, 0x46),
                CardRadius: 6, ButtonRadius: 4, KeyRadius: 3)),
        new ThemeInfo("material3", "Material 3 Expressive",
            "Kräftige Farben, runde Formen und Knöpfe, die beim Drücken federnd ihre Form ändern.",
            "Themes/Material3Expressive.xaml",
            new ThemePreview(
                Rgb(0x1A, 0x11, 0x14), Rgb(0x27, 0x1D, 0x20), Rgb(0x27, 0x1D, 0x20), Rgb(0xFF, 0xB0, 0xD0), Rgb(0x5F, 0x11, 0x44),
                Rgb(0x7C, 0x2A, 0x5A), Rgb(0xFF, 0xD8, 0xE7), Rgb(0xFF, 0xB0, 0xD0), Rgb(0xD6, 0xC1, 0xC6), Rgb(0x5A, 0x3F, 0x49),
                CardRadius: 14, ButtonRadius: -1, KeyRadius: 4)),
        new ThemeInfo("acrylic", "Acrylic",
            "Wie Classic, aber durchscheinend: Was hinter dem Fenster liegt, schimmert verschwommen durch. Ab Windows 11.",
            "Themes/Acrylic.xaml",
            new ThemePreview(
                Rgb(0x09, 0x09, 0x0B), Argb(0x14, 0xFF, 0xFF, 0xFF), Argb(0x30, 0xFF, 0xFF, 0xFF), Rgb(0xFA, 0xFA, 0xFA), Rgb(0x09, 0x09, 0x0B),
                Argb(0x1F, 0xFF, 0xFF, 0xFF), Rgb(0xFA, 0xFA, 0xFA), Rgb(0xFA, 0xFA, 0xFA), Rgb(0xB4, 0xB4, 0xBC), Argb(0x38, 0xFF, 0xFF, 0xFF),
                CardRadius: 6, ButtonRadius: 4, KeyRadius: 3),
            Glass: true),
    };

    /// <summary>Das Design, mit dem die App gerade läuft.</summary>
    public static ThemeInfo Active => Get(ActiveId);

    /// <summary>Das Design, mit dem die App gerade läuft.</summary>
    public static string ActiveId { get; private set; } = DefaultId;

    public static ThemeInfo Get(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    /// <summary>Lädt das gespeicherte Design. Muss vor dem ersten Fenster laufen (Program.Main).</summary>
    public static void ApplyAtStartup(Application app)
    {
        var theme = Get(ReadSavedString(nameof(AppSettings.Theme)));
        if (theme.Id == DefaultId) return; // Dark.xaml steckt schon in App.xaml

        try
        {
            var dictionary = new ResourceDictionary { Source = new Uri("pack://application:,,,/" + theme.Source, UriKind.Absolute) };
            var merged = app.Resources.MergedDictionaries;
            if (merged.Count > 0) merged[0] = dictionary; else merged.Add(dictionary);
            ActiveId = theme.Id;
            if (theme.Id == Material3Id)
                Material3Palettes.Apply(app, ReadSavedString(nameof(AppSettings.M3Palette)));
        }
        catch
        {
            // Defektes Design: lieber mit dem Standard starten als gar nicht.
        }
    }

    /// <summary>Liest ein einzelnes Textfeld (z. B. "Theme") aus settings.json, ohne die ganzen Einstellungen zu laden.</summary>
    private static string? ReadSavedString(string name)
    {
        try
        {
            if (!File.Exists(SettingsStore.FilePath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(SettingsStore.FilePath));
            return doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Schließt die App sauber (speichert, gibt Hotkeys frei) und startet sie neu.</summary>
    public static void Restart(Window main)
    {
        var exe = Environment.ProcessPath;
        if (exe == null) return;
        // Erst nach dem Beenden starten, damit Hotkeys und der Port der Handy-Fernbedienung wieder frei sind.
        Application.Current.Exit += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); } catch { }
        };
        main.Close();
    }

    /// <summary>Hintergrundfarbe des aktiven Designs (für die Windows-Titelleiste).</summary>
    public static Color BackgroundColor =>
        Application.Current?.TryFindResource("BgColor") is Color c ? c : Rgb(0x09, 0x09, 0x0B);

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
    private static Color Argb(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);
}
