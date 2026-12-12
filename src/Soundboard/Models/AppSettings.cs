using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Soundboard.Audio;

namespace Soundboard.Models;

public sealed class AppSettings
{
    public List<SoundItem> Sounds { get; set; } = new();
    public List<SoundGroup> Groups { get; set; } = new();
    public Hotkey? StopHotkey { get; set; }

    /// <summary>Läuft ein Sound schon, stoppt ein erneuter Druck (Hotkey/Button) ihn, statt ihn doppelt abzuspielen.</summary>
    public bool ToggleToStop { get; set; } = true;

    /// <summary>Ansicht der Sounds: Liste (Zeilen) oder Raster (Kacheln).</summary>
    public SoundView SoundView { get; set; } = SoundView.List;

    /// <summary>Ausgabegerät, das Discord als Mikrofon hört (z.B. "CABLE Input").</summary>
    public string? CableDeviceId { get; set; }

    /// <summary>Ausgabegerät zum Selbst-Mithören (Kopfhörer). Null = aus.</summary>
    public string? MonitorDeviceId { get; set; }

    public string? MicDeviceId { get; set; }
    public bool MicPassthrough { get; set; } = true;
    public double MicVolume { get; set; } = 1.0;
    public double MasterVolume { get; set; } = 1.0;
    public bool FirstRun { get; set; } = true;

    /// <summary>Persönlicher, kostenloser API-Schlüssel für die Online-Suche (freesound.org/apiv2/apply).</summary>
    public string? FreesoundApiKey { get; set; }

    /// <summary>Aktuell gewählter Stimmeffekt fürs Mikrofon.</summary>
    public VoiceEffect VoiceEffect { get; set; } = VoiceEffect.None;

    /// <summary>Globale Hotkeys zum Umschalten der Stimmeffekte.</summary>
    public List<EffectHotkey> EffectHotkeys { get; set; } = new();

    /// <summary>Handy-Fernbedienung (Webserver im WLAN) beim Start einschalten.</summary>
    public bool RemoteEnabled { get; set; }
    public int RemotePort { get; set; } = 8765;

    /// <summary>Zugangscode für die Handy-Seite. Wird beim ersten Einschalten erzeugt.</summary>
    public string? RemoteToken { get; set; }
}

public enum SoundView { List, Grid }

public sealed class EffectHotkey
{
    public VoiceEffect Effect { get; set; }
    public Hotkey Hotkey { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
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
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch
        {
            // Kaputte Datei: Sicherung anlegen und mit leeren Einstellungen starten.
            try { File.Copy(FilePath, FilePath + ".bak", true); } catch { }
        }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
        File.Move(tmp, FilePath, true);
    }
}
