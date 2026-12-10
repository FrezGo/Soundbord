using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Soundboard.Models;

namespace Soundboard.Hotkeys;

/// <summary>Kleiner Dialog, der die nächste gedrückte Tastenkombination aufnimmt.</summary>
public sealed class HotkeyCaptureWindow : Window
{
    private readonly TextBlock _hint;

    public Hotkey? Result { get; private set; }
    public bool Cleared { get; private set; }

    public HotkeyCaptureWindow(Window owner, string target)
    {
        Owner = owner;
        Title = "Hotkey festlegen";
        Width = 380;
        Height = 170;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _hint = new TextBlock
        {
            Margin = new Thickness(16),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Text = $"Hotkey für „{target}“:\n\nDrücke jetzt die Tastenkombination.\nEsc = Abbrechen, Entf = Hotkey entfernen",
        };
        Content = _hint;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        if (key == Key.Escape && mods == ModifierKeys.None)
        {
            DialogResult = false;
            return;
        }
        if ((key == Key.Delete || key == Key.Back) && mods == ModifierKeys.None)
        {
            Cleared = true;
            DialogResult = true;
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None)
        {
            return; // warten, bis eine "echte" Taste dazukommt
        }

        Result = new Hotkey(mods, key);
        DialogResult = true;
    }
}
