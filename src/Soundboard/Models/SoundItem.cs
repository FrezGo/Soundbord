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

    public string Name
    {
        get => _name;
        set { if (Set(ref _name, value)) OnPropertyChanged(nameof(Initial)); }
    }
    public string FilePath { get => _filePath; set => Set(ref _filePath, value); }

    private string? _imagePath;

    /// <summary>Bild der Kachel (Kopie unter %AppData%\Soundboard\Images). Null = kein Bild, dann ein Farbverlauf.</summary>
    public string? ImagePath
    {
        get => _imagePath;
        set { if (Set(ref _imagePath, string.IsNullOrWhiteSpace(value) ? null : value)) OnPropertyChanged(nameof(HasImage)); }
    }

    [JsonIgnore] public bool HasImage => ImagePath != null;

    /// <summary>Anfangsbuchstabe für Kacheln ohne Bild.</summary>
    [JsonIgnore]
    public string Initial => Name.Trim() is { Length: > 0 } n ? char.ToUpperInvariant(n[0]).ToString() : "♪";

    /// <summary>Lautstärke dieses Sounds, 0 bis 1.5 (150 %).</summary>
    public double Volume { get => _volume; set => Set(ref _volume, value); }

    private double _trimStart;
    private double _trimEnd;

    /// <summary>Zuschneiden: Start in Sekunden (0 = vom Anfang). Die Datei selbst bleibt unverändert.</summary>
    public double TrimStart
    {
        get => _trimStart;
        set { if (Set(ref _trimStart, Math.Max(0, value))) OnTrimChanged(); }
    }

    /// <summary>Zuschneiden: Ende in Sekunden (0 = bis zum Schluss).</summary>
    public double TrimEnd
    {
        get => _trimEnd;
        set { if (Set(ref _trimEnd, Math.Max(0, value))) OnTrimChanged(); }
    }

    [JsonIgnore] public bool IsTrimmed => TrimStart > 0 || TrimEnd > 0;

    [JsonIgnore]
    public string TrimToolTip => IsTrimmed
        ? $"Zuschneiden (gerade {FormatSeconds(TrimStart)} bis {(TrimEnd > 0 ? FormatSeconds(TrimEnd) : "Ende")})"
        : "Zuschneiden";

    private void OnTrimChanged()
    {
        OnPropertyChanged(nameof(IsTrimmed));
        OnPropertyChanged(nameof(TrimToolTip));
    }

    public static string FormatSeconds(double seconds) => seconds.ToString("0.00") + " s";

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
