using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Soundboard.Models;
using Soundboard.Themes;

namespace Soundboard.Hotkeys;

/// <summary>Kleiner Dialog, der die nächste gedrückte Tastenkombination aufnimmt.</summary>
public sealed class HotkeyCaptureWindow : Window
{
    public Hotkey? Result { get; private set; }
    public bool Cleared { get; private set; }

    public HotkeyCaptureWindow(Window owner, string target)
    {
        Owner = owner;
        Title = "Hotkey festlegen";
        Width = 400;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("BgBrush");
        FontFamily = (FontFamily)FindResource("UiFont");

        var muted = (Brush)FindResource("MutedBrush");
        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 24) };
        panel.Children.Add(new TextBlock { Text = "Hotkey für", Foreground = muted, FontSize = 12 });
        panel.Children.Add(new TextBlock
        {
            Text = target, FontSize = 16, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 2, 0, 16), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        panel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            Background = (Brush)FindResource("CardBrush"),
            Padding = new Thickness(14, 18, 14, 18),
            Child = new TextBlock
            {
                Text = "Drücke jetzt die Tastenkombination …",
                HorizontalAlignment = HorizontalAlignment.Center,
                FontFamily = (FontFamily)FindResource("MonoFont"),
            },
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Esc = Abbrechen   ·   Entf = Hotkey entfernen",
            Foreground = (Brush)FindResource("SubtleBrush"), FontSize = 12,
            Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
        });
        Content = panel;

        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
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
