using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Soundboard.Imaging;
using Soundboard.Models;

namespace Soundboard;

/// <summary>
/// Bearbeitungsmodus: Ohne ihn lassen sich Sounds nur abspielen. Erst „✎ Bearbeiten“ (nur in der Listenansicht)
/// schaltet Namen, Bilder, Hotkeys, Lautstärke, Zuschneiden und Entfernen frei, außerdem Umbenennen/Löschen von Boards.
/// Startet immer ausgeschaltet, damit man nicht aus Versehen etwas verstellt.
/// </summary>
public partial class MainWindow
{
    public static readonly DependencyProperty IsEditingProperty = DependencyProperty.Register(
        nameof(IsEditing), typeof(bool), typeof(MainWindow), new PropertyMetadata(false, (d, _) => ((MainWindow)d).OnEditingChanged()));

    /// <summary>Wird von den Vorlagen in MainWindow.xaml gebunden.</summary>
    public bool IsEditing
    {
        get => (bool)GetValue(IsEditingProperty);
        set => SetValue(IsEditingProperty, value);
    }

    private void Edit_Click(object sender, RoutedEventArgs e) => IsEditing = !IsEditing;

    private void OnEditingChanged()
    {
        bool on = IsEditing;
        // Nie Style = null setzen (sonst heller Windows-Standard); aus = normaler dunkler Button, an = weiß.
        EditButton.Style = (Style)(on ? FindResource("PrimaryButton") : FindResource(typeof(System.Windows.Controls.Button)));
        EditButton.ToolTip = on
            ? "Fertig: Bearbeitungsmodus beenden"
            : "Bearbeiten: Namen, Bilder, Hotkeys, Lautstärke ändern, zuschneiden und entfernen";
        RenameBoardButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        DeleteBoardButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) Keyboard.ClearFocus(); // offene Namensfelder abschließen
        BuildBoardTabs();
        SetStatus(on ? "Bearbeitungsmodus an: Namen, Bilder, Hotkeys und Lautstärke lassen sich jetzt ändern." : "Bereit", StatusKind.Ok);
    }

    // ---------- Bilder ----------

    private void Image_Click(object sender, MouseButtonEventArgs e)
    {
        if (!IsEditing || ItemOf(sender) is not { } item) return;
        e.Handled = true;
        var dialog = new OpenFileDialog
        {
            Title = $"Bild für „{item.Name}“ wählen",
            Filter = SoundImages.FileFilter + "|Alle Dateien (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true) SetImage(item, dialog.FileName);
    }

    private void RemoveImage_Click(object sender, MouseButtonEventArgs e)
    {
        if (!IsEditing || ItemOf(sender) is not { } item || item.ImagePath == null) return;
        e.Handled = true;
        var old = item.ImagePath;
        item.ImagePath = null;
        ReleaseImage(old);
        SetStatus($"Bild von „{item.Name}“ entfernt.", StatusKind.Ok);
    }

    private void SetImage(SoundItem item, string file)
    {
        try
        {
            var old = item.ImagePath;
            item.ImagePath = SoundImages.Import(file);
            ReleaseImage(old);
            SetStatus($"Bild für „{item.Name}“ gesetzt.", StatusKind.Ok);
        }
        catch (Exception ex)
        {
            SetStatus($"Bild konnte nicht übernommen werden: {ex.Message}", StatusKind.Warning);
        }
    }

    /// <summary>Löscht die Bildkopie, wenn kein anderer Sound sie mehr benutzt.</summary>
    private void ReleaseImage(string? path)
    {
        if (path == null || AllSounds.Any(s => string.Equals(s.ImagePath, path, StringComparison.OrdinalIgnoreCase))) return;
        SoundImages.DeleteOwned(path);
    }

    /// <summary>Bild auf einen Sound gezogen (nur im Bearbeitungsmodus).</summary>
    /// <returns>true, wenn der Drop damit erledigt ist.</returns>
    private bool TryDropImage(DragEventArgs e, string[] paths)
    {
        if (!IsEditing || paths.Length != 1 || !File.Exists(paths[0]) || !SoundImages.IsSupported(paths[0])) return false;
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not SoundItem item) return false;
        SetImage(item, paths[0]);
        return true;
    }
}
