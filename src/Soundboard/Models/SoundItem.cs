using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Soundboard.Models;

public sealed class SoundItem : INotifyPropertyChanged
{
    private string _name = "";
    private string _filePath = "";
    private double _volume = 1.0;
    private Hotkey? _hotkey;

    public string Name { get => _name; set => Set(ref _name, value); }
    public string FilePath { get => _filePath; set => Set(ref _filePath, value); }

    /// <summary>Lautstärke dieses Sounds, 0 bis 1.5 (150 %).</summary>
    public double Volume { get => _volume; set => Set(ref _volume, value); }

    public Hotkey? Hotkey
    {
        get => _hotkey;
        set { if (Set(ref _hotkey, value)) OnPropertyChanged(nameof(HotkeyText)); }
    }

    [JsonIgnore]
    public string HotkeyText => Hotkey?.ToString() ?? "Hotkey festlegen…";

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
