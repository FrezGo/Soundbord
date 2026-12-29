using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Soundboard.Audio;

namespace Soundboard.Models;

public sealed class AppSettings
{
    /// <summary>Reiter mit eigenen Sounds und Gruppen. Es gibt immer mindestens eins.</summary>
    public List<Board> Boards { get; set; } = new();

    /// <summary>Index des zuletzt geöffneten Boards.</summary>
    public int ActiveBoard { get; set; }

    /// <summary>Alt (bis v0.3): Sounds ohne Boards. Wird beim Laden ins erste Board verschoben.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SoundItem>? Sounds { get; set; }

    /// <summary>Alt (bis v0.3): Gruppen ohne Boards. Wird beim Laden ins erste Board verschoben.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SoundGroup>? Groups { get; set; }

    /// <summary>Verschiebt alte Sounds/Gruppen ohne Verlust in ein Standard-Board.</summary>
    /// <returns>true, wenn etwas umgebaut wurde.</returns>
    public bool MigrateToBoards()
    {
        bool legacy = Sounds is { Count: > 0 } || Groups is { Count: > 0 };
        if (Boards.Count == 0 || legacy)
        {
            var target = Boards.FirstOrDefault();
            if (target == null)
            {
                target = new Board { Name = "Mein Board" };
                Boards.Add(target);
            }
            foreach (var s in Sounds ?? new()) target.Sounds.Add(s);
            foreach (var g in Groups ?? new()) target.Groups.Add(g);
        }
        Sounds = null;
        Groups = null;
        ActiveBoard = Math.Clamp(ActiveBoard, 0, Boards.Count - 1);
        return legacy;
    }
    public Hotkey? StopHotkey { get; set; }

    /// <summary>Läuft ein Sound schon, stoppt ein erneuter Druck (Hotkey/Button) ihn, statt ihn doppelt abzuspielen.</summary>
    public bool ToggleToStop { get; set; } = true;

    /// <summary>An: Hotkeys aller Boards sind gleichzeitig aktiv (global). Aus: nur die des offenen Boards,
    /// dieselbe Taste darf dann in jedem Board etwas anderes abspielen. Stopp und Stimmeffekte gelten immer.</summary>
    public bool HotkeysAllBoards { get; set; } = true;

    /// <summary>Mit Windows starten (minimiert, damit die Hotkeys gleich nach dem Anmelden gehen).</summary>
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Gewähltes Design (siehe Themes/ThemeManager.cs), z. B. "dark" oder "material3". Wirkt nach einem Neustart.</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>Farbpalette für das Design „Material 3 Expressive“ (siehe Themes/Material3Palettes.cs), z. B. "rosa". Wirkt nach einem Neustart.</summary>
    public string M3Palette { get; set; } = "rosa";

    /// <summary>Ansicht der Sounds: Liste (Zeilen) oder Raster (Kacheln).</summary>
    public SoundView SoundView { get; set; } = SoundView.List;

    /// <summary>Fensterhintergrund: Acrylic (durchscheinend), Mica (Hintergrundbild) oder deckend. Braucht Windows 11 22H2.</summary>
    public WindowBackdrop WindowBackdrop { get; set; } = WindowBackdrop.Acrylic;

    /// <summary>Abdunkeln des durchscheinenden Hintergrunds, 0.2 (sehr durchsichtig) bis 0.95 (fast deckend).</summary>
    public double BackdropTint { get; set; } = 0.65;

    /// <summary>Ausgabegerät, das Discord als Mikrofon hört (z.B. "CABLE Input").</summary>
    public string? CableDeviceId { get; set; }

    /// <summary>Ausgabegerät zum Selbst-Mithören (Kopfhörer). Null = aus.</summary>
    public string? MonitorDeviceId { get; set; }

    public string? MicDeviceId { get; set; }
    public bool MicPassthrough { get; set; } = true;

    /// <summary>Sounds auch über das virtuelle Kabel an Discord senden. Aus: nur selbst hören.</summary>
    public bool SendSoundsToDiscord { get; set; } = true;
    public double MicVolume { get; set; } = 1.0;
    public double MasterVolume { get; set; } = 1.0;
    public bool FirstRun { get; set; } = true;

    /// <summary>Aktuell gewählter Stimmeffekt fürs Mikrofon.</summary>
    public VoiceEffect VoiceEffect { get; set; } = VoiceEffect.None;

    /// <summary>Stufe des Autotune-Reglers, 0 (Halbton) bis 5 (Oktave), siehe AutotuneLevel. Standard: Terz.</summary>
    public int AutotuneLevel { get; set; } = 2;

    /// <summary>Globale Hotkeys zum Umschalten der Stimmeffekte.</summary>
    public List<EffectHotkey> EffectHotkeys { get; set; } = new();

    /// <summary>Handy-Fernbedienung (Webserver im WLAN) beim Start einschalten.</summary>
    public bool RemoteEnabled { get; set; }
    public int RemotePort { get; set; } = 8765;

    /// <summary>Zugangscode für die Handy-Seite. Wird beim ersten Einschalten erzeugt.</summary>
    public string? RemoteToken { get; set; }
}

public enum SoundView { List, Grid }

public enum WindowBackdrop { Acrylic, Mica, Solid }

public sealed class EffectHotkey
{
    public VoiceEffect Effect { get; set; }
    public Hotkey Hotkey { get; set; }
}

public static class SettingsStore
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Soundboard", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
                // Vor dem Umbau auf Boards eine Sicherung der alten Datei behalten.
                if (settings.Sounds is { Count: > 0 } || settings.Groups is { Count: > 0 })
                    try { File.Copy(FilePath, FilePath + ".vor-boards.bak", true); } catch { }
                settings.MigrateToBoards();
                return settings;
            }
        }
        catch
        {
            // Kaputte Datei: Sicherung anlegen und mit leeren Einstellungen starten.
            try { File.Copy(FilePath, FilePath + ".bak", true); } catch { }
        }
        var fresh = new AppSettings();
        fresh.MigrateToBoards();
        return fresh;
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
        File.Move(tmp, FilePath, true);
    }
}
