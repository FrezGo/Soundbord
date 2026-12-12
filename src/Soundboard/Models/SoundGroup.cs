using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Soundboard.Audio;

namespace Soundboard.Models;

public enum GroupMode
{
    /// <summary>Zufälliger Sound; jeder kommt einmal dran, bevor sich etwas wiederholt.</summary>
    Random,

    /// <summary>Sounds der Reihe nach (alphabetisch), danach wieder von vorn.</summary>
    Sequence,
}

/// <summary>
/// Ein Ordner mit Sounds, der über einen Hotkey abgespielt wird: zufällig oder der Reihe nach.
/// Der Ordner wird bei jedem Abspielen neu gelesen, neue Dateien sind also sofort dabei.
/// </summary>
public sealed class SoundGroup : INotifyPropertyChanged
{
    private static readonly Random Rng = new();

    private string _name = "";
    private string _folderPath = "";
    private double _volume = 1.0;
    private GroupMode _mode = GroupMode.Random;
    private Hotkey? _hotkey;
    private int _fileCount;

    // Laufzeitzustand, wird nicht gespeichert.
    private readonly List<string> _bag = new();
    private string? _last;
    private int _next;

    public string Name { get => _name; set => Set(ref _name, value); }

    public string FolderPath
    {
        get => _folderPath;
        set { if (Set(ref _folderPath, value)) OnPropertyChanged(nameof(Description)); }
    }

    public double Volume { get => _volume; set => Set(ref _volume, value); }

    public GroupMode Mode
    {
        get => _mode;
        set
        {
            if (!Set(ref _mode, value)) return;
            _bag.Clear();
            _next = 0;
            OnPropertyChanged(nameof(ModeText));
            OnPropertyChanged(nameof(ModeIcon));
        }
    }

    public Hotkey? Hotkey
    {
        get => _hotkey;
        set { if (Set(ref _hotkey, value)) OnPropertyChanged(nameof(HotkeyText)); }
    }

    [JsonIgnore] public string HotkeyText => Hotkey?.ToString() ?? "Hotkey festlegen…";
    [JsonIgnore] public string ModeText => Mode == GroupMode.Random ? "Zufällig" : "Der Reihe nach";
    [JsonIgnore] public string ModeIcon => Mode == GroupMode.Random ? "🎲" : "⇢";

    [JsonIgnore]
    public string Description => (_fileCount == 1 ? "1 Sound" : $"{_fileCount} Sounds") + " · " + FolderPath;

    /// <summary>Alle unterstützten Audiodateien im Ordner (inkl. Unterordner), alphabetisch.</summary>
    public List<string> ScanFiles()
    {
        List<string> files;
        try
        {
            files = Directory.Exists(FolderPath)
                ? Directory.EnumerateFiles(FolderPath, "*", SearchOption.AllDirectories)
                    .Where(AudioFormats.IsSupported)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList()
                : new List<string>();
        }
        catch
        {
            files = new List<string>();
        }

        if (files.Count != _fileCount)
        {
            _fileCount = files.Count;
            OnPropertyChanged(nameof(Description));
        }
        return files;
    }

    /// <summary>Wählt den nächsten Sound je nach Modus. Null, wenn der Ordner leer ist oder fehlt.</summary>
    public string? NextFile()
    {
        var files = ScanFiles();
        if (files.Count == 0) return null;

        if (Mode == GroupMode.Sequence)
        {
            if (_next >= files.Count) _next = 0;
            return files[_next++];
        }

        // "Beutel": jeder Sound kommt einmal dran, bevor gemischt neu begonnen wird.
        _bag.RemoveAll(f => !files.Contains(f));
        if (_bag.Count == 0)
        {
            _bag.AddRange(files);
            // Nicht denselben Sound zweimal hintereinander (wenn es mehr als einen gibt).
            if (_bag.Count > 1 && _last != null) _bag.Remove(_last);
        }

        int i = Rng.Next(_bag.Count);
        var pick = _bag[i];
        _bag.RemoveAt(i);
        _last = pick;
        return pick;
    }

    private bool _isPlaying;

    /// <summary>Läuft gerade (Laufzeitzustand, wird nicht gespeichert). Der Play-Button zeigt dann ■.</summary>
    [JsonIgnore]
    public bool IsPlaying
    {
        get => _isPlaying;
        set { if (Set(ref _isPlaying, value)) OnPropertyChanged(nameof(PlayIcon)); }
    }

    [JsonIgnore] public string PlayIcon => IsPlaying ? "■" : "▶";

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
