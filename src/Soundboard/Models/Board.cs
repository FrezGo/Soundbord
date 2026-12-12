using System.Collections.ObjectModel;

namespace Soundboard.Models;

/// <summary>
/// Ein Reiter mit eigenen Sounds und Zufallsgruppen. Die Hotkeys aller Boards bleiben gleichzeitig aktiv,
/// deshalb ist jede Tastenkombination app-weit nur einmal vergeben.
/// </summary>
public sealed class Board
{
    public string Name { get; set; } = "Board";
    public ObservableCollection<SoundItem> Sounds { get; set; } = new();
    public ObservableCollection<SoundGroup> Groups { get; set; } = new();

    /// <summary>Ordner mit den Dateien eines importierten Boards (in %AppData%\Soundboard\Boards). Null bei eigenen Boards.</summary>
    public string? ImportFolder { get; set; }
}
