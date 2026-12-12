using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Soundboard.Themes;

namespace Soundboard.Dialogs;

/// <summary>Kleiner dunkler Dialog mit einem Textfeld (z.B. Board-Name).</summary>
public sealed class TextInputWindow : Window
{
    private readonly TextBox _box;

    private TextInputWindow(Window owner, string title, string label, string value)
    {
        Owner = owner;
        Title = title;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("BgBrush");
        FontFamily = (FontFamily)FindResource("UiFont");

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 24) };
        panel.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
        _box = new TextBox { Text = value, MaxLength = 40 };
        panel.Children.Add(_box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Style = (Style)FindResource("PrimaryButton") };
        ok.Click += (_, _) => { if (_box.Text.Trim().Length > 0) DialogResult = true; };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        Content = panel;

        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); Keyboard.Focus(_box); };
    }

    /// <returns>Der eingegebene Text (getrimmt) oder null bei Abbruch.</returns>
    public static string? Ask(Window owner, string title, string label, string value)
    {
        var dialog = new TextInputWindow(owner, title, label, value);
        return dialog.ShowDialog() == true ? dialog._box.Text.Trim() : null;
    }
}
