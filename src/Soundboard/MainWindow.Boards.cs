using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Soundboard.Models;
using Soundboard.Sharing;

namespace Soundboard;

/// <summary>
/// Boards (Reiter): jedes hat eigene Sounds und Gruppen. Standardmäßig bleiben die Hotkeys aller Boards aktiv,
/// damit man im Spiel nicht erst den Reiter wechseln muss; per Einstellung nur die des offenen Boards (HotkeysAllBoards).
/// Boards lassen sich als .soundboard-Datei teilen.
/// </summary>
public partial class MainWindow
{
    private Board _board = null!;

    private IEnumerable<SoundItem> AllSounds => _settings.Boards.SelectMany(b => b.Sounds);
    private IEnumerable<SoundGroup> AllGroups => _settings.Boards.SelectMany(b => b.Groups);

    private void InitBoards()
    {
        foreach (var board in _settings.Boards) HookBoard(board);
        SwitchBoard(_settings.Boards[_settings.ActiveBoard], animate: false);
    }

    private void HookBoard(Board board)
    {
        foreach (var sound in board.Sounds) HookSound(sound);
        foreach (var group in board.Groups) HookGroup(group);
        board.Sounds.CollectionChanged += (_, _) => { if (board == _board) { UpdateEmptyHint(); BuildBoardTabs(); } };
        board.Groups.CollectionChanged += (_, _) => { if (board == _board) { UpdateGroupsVisibility(); UpdateEmptyHint(); } };
    }

    private void SwitchBoard(Board board, bool animate = true)
    {
        _board = board;
        SoundList.ItemsSource = board.Sounds;
        SoundGrid.ItemsSource = board.Sounds;
        GroupList.ItemsSource = board.Groups;
        UpdateGroupsVisibility();
        UpdateEmptyHint();
        BuildBoardTabs();
        if (!_settings.HotkeysAllBoards) RegisterHotkeys();
        ScheduleSave();

        if (animate)
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ease };
            BoardContent.BeginAnimation(OpacityProperty, fade);
        }
    }

    /// <summary>Ein Reiter pro Board; das offene ist hervorgehoben. Doppelklick benennt um (im Bearbeitungsmodus).</summary>
    private void BuildBoardTabs()
    {
        BoardTabs.Children.Clear();
        foreach (var board in _settings.Boards)
        {
            bool on = board == _board;
            var button = new Button
            {
                Content = board.Name,
                // Aussehen kommt vom Design (Material 3: Reiter mit Indikator, sonst Knopf)
                Style = (Style)FindResource(on ? "BoardTabActiveButton" : "BoardTabButton"),
                ToolTip = (board.Sounds.Count == 1 ? "1 Sound" : $"{board.Sounds.Count} Sounds")
                          + (board.Groups.Count > 0 ? $", {board.Groups.Count} Gruppe(n)" : "")
                          + (IsEditing ? "\nDoppelklick: umbenennen" : ""),
            };
            var current = board;
            button.Click += (_, _) => { if (current != _board) SwitchBoard(current); };
            button.MouseDoubleClick += (_, e) => { if (!IsEditing) return; e.Handled = true; RenameBoard(current); };
            BoardTabs.Children.Add(button);
        }

        var add = new Button
        {
            Content = "+",
            Style = (Style)FindResource("GhostButton"),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 6, 6),
            ToolTip = "Neues Board anlegen",
        };
        add.Click += AddBoard_Click;
        BoardTabs.Children.Add(add);

        DeleteBoardButton.IsEnabled = _settings.Boards.Count > 1;
    }

    private void AddBoard_Click(object sender, RoutedEventArgs e)
    {
        var name = Dialogs.TextInputWindow.Ask(this, "Neues Board", "Name des Boards", $"Board {_settings.Boards.Count + 1}");
        if (name == null) return;
        var board = new Board { Name = name };
        HookBoard(board);
        _settings.Boards.Add(board);
        SwitchBoard(board);
        SetStatus($"Board „{name}“ angelegt. Füge jetzt Sounds hinzu.", StatusKind.Ok);
    }

    private void RenameBoard_Click(object sender, RoutedEventArgs e) => RenameBoard(_board);

    private void RenameBoard(Board board)
    {
        var name = Dialogs.TextInputWindow.Ask(this, "Board umbenennen", "Neuer Name", board.Name);
        if (name == null || name == board.Name) return;
        board.Name = name;
        BuildBoardTabs();
        ScheduleSave();
    }

    private void DeleteBoard_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.Boards.Count <= 1) return;
        var board = _board;
        int count = board.Sounds.Count + board.Groups.Count;
        if (count > 0 && MessageBox.Show(this,
                $"Board „{board.Name}“ mit {count} Sound(s)/Gruppe(n) löschen?" +
                (board.ImportFolder != null ? "\n\nDie importierten Audiodateien werden mit gelöscht." : "\n\nDeine Audiodateien selbst bleiben erhalten."),
                "Board löschen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        int index = _settings.Boards.IndexOf(board);
        _settings.Boards.Remove(board);
        if (board.ImportFolder != null)
        {
            StopAll(); // sonst sind Dateien evtl. noch geöffnet
            foreach (var s in board.Sounds) _engine.Invalidate(s.FilePath);
            BoardPackage.DeleteImportFolder(board);
        }
        foreach (var s in board.Sounds) ReleaseImage(s.ImagePath);
        SwitchBoard(_settings.Boards[Math.Min(index, _settings.Boards.Count - 1)]);
        RegisterHotkeys();
        SetStatus($"Board „{board.Name}“ gelöscht.");
    }

    // ---------- Teilen ----------

    private static bool IsBoardFile(string path) =>
        string.Equals(Path.GetExtension(path), BoardPackage.Extension, StringComparison.OrdinalIgnoreCase);

    private void ShareBoard_Click(object sender, RoutedEventArgs e)
    {
        var board = _board;
        if (board.Sounds.Count == 0 && board.Groups.Count == 0)
        {
            SetStatus("Dieses Board ist noch leer, es gibt nichts zu teilen.", StatusKind.Warning);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Board teilen: als Datei speichern",
            FileName = BoardPackage.SafeName(board.Name) + BoardPackage.Extension,
            Filter = BoardPackage.FileFilter,
            DefaultExt = BoardPackage.Extension,
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var result = BoardPackage.Export(board, dialog.FileName, includeHotkeys: true);
            var size = new FileInfo(dialog.FileName).Length / 1024.0 / 1024.0;
            var text = $"„{board.Name}“ gespeichert ({size:0.#} MB). Schick die Datei deinen Freunden, sie ziehen sie einfach ins Soundboard-Fenster.";
            if (result.Missing.Count > 0)
                text += $" Fehlende Dateien übersprungen: {string.Join(", ", result.Missing)}";
            SetStatus(text, result.Missing.Count > 0 ? StatusKind.Warning : StatusKind.Ok);
        }
        catch (Exception ex)
        {
            SetStatus("Board konnte nicht gespeichert werden: " + ex.Message, StatusKind.Warning);
        }
    }

    private void ImportBoard_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Geteiltes Board importieren", Filter = BoardPackage.FileFilter, Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var file in dialog.FileNames) ImportBoardFile(file);
    }

    private void ImportBoardFile(string path)
    {
        Board board;
        try
        {
            board = BoardPackage.Import(path);
        }
        catch (Exception ex)
        {
            SetStatus($"„{Path.GetFileName(path)}“ konnte nicht importiert werden: {ex.Message}", StatusKind.Warning);
            return;
        }

        // Eigene Hotkeys gehen vor: belegte Tasten bekommt das importierte Board nicht.
        // Bei Hotkeys pro Board stören nur Stopp und Stimmeffekte, die immer gelten.
        var used = _settings.HotkeysAllBoards
            ? new HashSet<Hotkey>(AllSounds.Select(s => s.Hotkey).Concat(AllGroups.Select(g => g.Hotkey)).OfType<Hotkey>())
            : new HashSet<Hotkey>();
        if (_settings.StopHotkey is { } stop) used.Add(stop);
        foreach (var h in _settings.EffectHotkeys) used.Add(h.Hotkey);

        int dropped = 0;
        foreach (var s in board.Sounds.Where(s => s.Hotkey is { } k && !used.Add(k))) { s.Hotkey = null; dropped++; }
        foreach (var g in board.Groups.Where(g => g.Hotkey is { } k && !used.Add(k))) { g.Hotkey = null; dropped++; }

        if (_settings.Boards.Any(b => b.Name == board.Name)) board.Name += " (importiert)";
        HookBoard(board);
        _settings.Boards.Add(board);
        SwitchBoard(board);
        RegisterHotkeys();

        var text = $"Board „{board.Name}“ importiert: {board.Sounds.Count} Sound(s)"
                   + (board.Groups.Count > 0 ? $", {board.Groups.Count} Gruppe(n)." : ".");
        if (dropped > 0) text += $" {dropped} Hotkey(s) waren bei dir schon belegt und wurden weggelassen.";
        SetStatus(text, dropped > 0 ? StatusKind.Warning : StatusKind.Ok);
    }
}
