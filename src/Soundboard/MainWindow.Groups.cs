using System.IO;
using System.Windows;
using Microsoft.Win32;
using Soundboard.Models;

namespace Soundboard;

/// <summary>Gruppen: ein Hotkey spielt einen zufälligen Sound aus einem Ordner (oder der Reihe nach).</summary>
public partial class MainWindow
{
    private void AddGroupItem(SoundGroup group)
    {
        HookGroup(group);
        _board.Groups.Add(group);
    }

    private void HookGroup(SoundGroup group)
    {
        group.PropertyChanged += (_, _) => ScheduleSave();
        group.ScanFiles(); // Anzahl für die Anzeige
    }

    private void UpdateGroupsVisibility() =>
        GroupsSection.Visibility = _board.Groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void AddGroupFolder(string folder)
    {
        if (_board.Groups.Any(g => string.Equals(g.FolderPath, folder, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus("Dieser Ordner ist schon eine Gruppe.");
            return;
        }

        var group = new SoundGroup { Name = Path.GetFileName(folder.TrimEnd('\\', '/')), FolderPath = folder };
        AddGroupItem(group);
        int count = group.ScanFiles().Count;
        SetStatus(count > 0
            ? $"Gruppe „{group.Name}“ mit {count} Sound(s) angelegt. Lege jetzt einen Hotkey fest."
            : $"Gruppe „{group.Name}“ angelegt, aber im Ordner liegen noch keine Audiodateien.",
            count > 0 ? StatusKind.Info : StatusKind.Warning);
        ScheduleSave();
    }

    private void AddGroup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Ordner mit Sounds für die Zufallsgruppe wählen" };
        if (dialog.ShowDialog(this) == true) AddGroupFolder(dialog.FolderName);
    }

    private static string GroupKeyOf(SoundGroup group) => "group:" + group.FolderPath;

    /// <summary>Spielt den nächsten Sound der Gruppe, oder stoppt den laufenden, wenn „Nochmal drücken stoppt“ an ist.</summary>
    private void PlayGroup(SoundGroup group)
    {
        var key = GroupKeyOf(group);
        if (_settings.ToggleToStop && _engine.Stop(key))
        {
            UpdatePlayingState();
            return;
        }

        var file = group.NextFile();
        if (file == null)
        {
            SetStatus($"In „{group.Name}“ wurden keine Audiodateien gefunden ({group.FolderPath}).", StatusKind.Warning);
            return;
        }

        try
        {
            _engine.Play(file, (float)group.Volume, key);
            Flash(group, GroupList);
            UpdatePlayingState();
            SetStatus($"{group.Name}: {Path.GetFileNameWithoutExtension(file)}");
        }
        catch (Exception ex)
        {
            SetStatus($"„{Path.GetFileName(file)}“ konnte nicht abgespielt werden: {ex.Message}", StatusKind.Warning);
        }
    }

    private static SoundGroup? GroupOf(object sender) => (sender as FrameworkElement)?.DataContext as SoundGroup;

    private void PlayGroup_Click(object sender, RoutedEventArgs e)
    {
        if (GroupOf(sender) is { } group) PlayGroup(group);
    }

    private void GroupMode_Click(object sender, RoutedEventArgs e)
    {
        if (GroupOf(sender) is { } group)
            group.Mode = group.Mode == GroupMode.Random ? GroupMode.Sequence : GroupMode.Random;
    }

    private void SetGroupHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (GroupOf(sender) is not { } group) return;
        if (!CaptureHotkey(group.Name, out var hotkey)) return;

        if (hotkey != null) ReleaseHotkey(hotkey.Value);
        group.Hotkey = hotkey;
        RegisterHotkeys();
        ScheduleSave();
    }

    private void RemoveGroup_Click(object sender, RoutedEventArgs e)
    {
        if (GroupOf(sender) is not { } group) return;
        _board.Groups.Remove(group);
        RegisterHotkeys();
        ScheduleSave();
    }

    /// <summary>Nimmt eine Tastenkombination allen anderen weg (Sounds, Gruppen, Stopp, Stimmeffekte), damit sie nur einmal belegt ist.
    /// Bei Hotkeys pro Board nur im offenen Board; everywhere (Stopp, Stimmeffekte) räumt alle Boards.</summary>
    private void ReleaseHotkey(Hotkey hotkey, bool everywhere = false)
    {
        bool all = everywhere || _settings.HotkeysAllBoards;
        IEnumerable<SoundItem> sounds = all ? AllSounds : _board.Sounds;
        IEnumerable<SoundGroup> groups = all ? AllGroups : _board.Groups;
        foreach (var s in sounds.Where(s => s.Hotkey == hotkey)) s.Hotkey = null;
        foreach (var g in groups.Where(g => g.Hotkey == hotkey)) g.Hotkey = null;
        if (_settings.StopHotkey == hotkey) { _settings.StopHotkey = null; UpdateStopHotkeyButton(); }
        if (_settings.EffectHotkeys.RemoveAll(h => h.Hotkey == hotkey) > 0) BuildEffectButtons();
    }
}
