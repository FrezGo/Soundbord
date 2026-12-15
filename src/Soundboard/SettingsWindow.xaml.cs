using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NAudio.CoreAudioApi;
using Soundboard.Audio;
using Soundboard.Themes;

namespace Soundboard;

/// <summary>
/// Eigenes Fenster für alle Einstellungen: Audiogeräte und Mikrofon, Hotkey-Verhalten und das Design.
/// Änderungen wirken sofort (außer dem Design, das nach einem Neustart übernommen wird).
/// </summary>
public partial class SettingsWindow : Window
{
    private static readonly AudioDevice Off = new(null, "(aus)");

    private readonly MainWindow _main;
    private bool _loading = true;

    /// <summary>true: Nutzer hat „Jetzt neu starten“ gewählt, das Hauptfenster startet die App neu.</summary>
    public bool RestartRequested { get; private set; }

    public SettingsWindow(MainWindow main)
    {
        _main = main;
        Owner = main;
        InitializeComponent();

        var settings = main.Settings;
        LoadDevices();
        MicCheck.IsChecked = settings.MicPassthrough;
        MicSlider.Value = settings.MicVolume;
        ToggleCheck.IsChecked = settings.ToggleToStop;
        AllBoardsCheck.IsChecked = settings.HotkeysAllBoards;
        AutostartCheck.IsChecked = settings.StartWithWindows;
        BackdropCombo.SelectedIndex = settings.WindowBackdrop == Models.WindowBackdrop.Mica ? 1 : 0;
        TintSlider.Value = Math.Clamp(settings.BackdropTint, 0.2, 0.95);
        BackdropCombo.IsEnabled = Backdrop.IsSupported;
        BackdropDiagnostics.Text = "Hauptfenster: " + (Backdrop.LastDiagnostics.Length > 0 ? Backdrop.LastDiagnostics : "–");
        if (!Backdrop.IsSupported)
            BackdropHint.Text = "Durchscheinende Fenster gibt es erst ab Windows 10 (Version 1803). Auf diesem PC sieht Acrylic aus wie Classic.";
        else if (!Backdrop.TransparencyEnabled)
            BackdropHint.Text = "In Windows sind die Transparenzeffekte ausgeschaltet, darum bleibt das Fenster deckend. Einschalten unter "
                + "Einstellungen › Personalisierung › Farben › Transparenzeffekte (der Energiesparmodus schaltet sie ebenfalls ab).";
        else if (!Backdrop.HasSystemBackdrop)
            BackdropHint.Text = "Dieses Windows ist älter als Windows 11 22H2: Statt echtem Acrylic gibt es eine einfache Unschärfe.";
        BackdropHint.Visibility = !Backdrop.IsSupported || !Backdrop.TransparencyEnabled || !Backdrop.HasSystemBackdrop
            ? Visibility.Visible : Visibility.Collapsed;
        BuildThemeOptions();
        _loading = false;
        ShowWarnings(main.AudioWarnings);

        SourceInitialized += (_, _) => Backdrop.Apply(this);
    }

    // ---------- Audio ----------

    private void LoadDevices()
    {
        var settings = _main.Settings;
        var render = AudioEngine.GetDevices(DataFlow.Render);
        var capture = AudioEngine.GetDevices(DataFlow.Capture);

        var cableList = new List<AudioDevice> { Off };
        cableList.AddRange(render);
        CableCombo.ItemsSource = cableList;

        var monitorList = new List<AudioDevice> { Off };
        monitorList.AddRange(render);
        MonitorCombo.ItemsSource = monitorList;

        MicCombo.ItemsSource = capture;

        CableCombo.SelectedItem = cableList.FirstOrDefault(d => d.Id == settings.CableDeviceId) ?? Off;
        MonitorCombo.SelectedItem = monitorList.FirstOrDefault(d => d.Id == settings.MonitorDeviceId) ?? Off;
        MicCombo.SelectedItem = capture.FirstOrDefault(d => d.Id == settings.MicDeviceId) ?? capture.FirstOrDefault();
    }

    private void Audio_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var settings = _main.Settings;
        settings.CableDeviceId = (CableCombo.SelectedItem as AudioDevice)?.Id;
        settings.MonitorDeviceId = (MonitorCombo.SelectedItem as AudioDevice)?.Id;
        settings.MicDeviceId = (MicCombo.SelectedItem as AudioDevice)?.Id;
        settings.MicPassthrough = MicCheck.IsChecked == true;
        ShowWarnings(_main.ApplyAudio());
    }

    private void ShowWarnings(IReadOnlyList<string> warnings)
    {
        var all = new List<string>();
        if (_main.Settings.CableDeviceId == null)
            all.Add("Kein Discord-Ausgang gewählt: Nur du hörst die Sounds. Installiere VB-CABLE und wähle oben „CABLE Input“.");
        all.AddRange(warnings);

        AudioWarningText.Text = string.Join("\n", all);
        AudioWarning.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MicSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loading) _main.SetMicVolume(e.NewValue);
    }

    // ---------- Hotkeys und Wiedergabe ----------

    private void ToggleCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading) _main.SetToggleToStop(ToggleCheck.IsChecked == true);
    }

    private void AutostartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading) _main.SetStartWithWindows(AutostartCheck.IsChecked == true);
    }

    private void AllBoardsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading) _main.SetHotkeysAllBoards(AllBoardsCheck.IsChecked == true);
    }

    // ---------- Design ----------

    /// <summary>Eine Karte pro Design mit einer kleinen Vorschau in dessen eigenen Farben und Formen.</summary>
    private void BuildThemeOptions()
    {
        var chosen = ThemeManager.Get(_main.Settings.Theme).Id;
        var accent = (Brush)FindResource("AccentBrush");
        var muted = (Brush)FindResource("MutedBrush");

        ThemePanel.Children.Clear();
        foreach (var theme in ThemeManager.All)
        {
            bool selected = theme.Id == chosen;

            var name = new DockPanel { Margin = new Thickness(4, 12, 4, 0) };
            if (selected)
            {
                var check = new TextBlock { Text = "Gewählt", Foreground = accent, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(check, Dock.Right);
                name.Children.Add(check);
            }
            name.Children.Add(new TextBlock { Text = theme.Name, FontWeight = FontWeights.SemiBold, FontSize = 14 });

            var content = new StackPanel { Width = 250 };
            content.Children.Add(new Border
            {
                // Ring um die gewählte Vorschau
                BorderBrush = selected ? accent : Brushes.Transparent,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(theme.Preview.CardRadius + 8),
                Padding = new Thickness(3),
                Child = BuildPreview(theme.Id == ThemeManager.Material3Id
                    ? Material3Palettes.Preview(Material3Palettes.Get(_main.Settings.M3Palette))
                    : theme.Preview, theme.Glass),
            });
            content.Children.Add(name);
            content.Children.Add(new TextBlock
            {
                Text = theme.Description, Foreground = muted, TextWrapping = TextWrapping.Wrap,
                FontSize = 12, Margin = new Thickness(4, 4, 4, 0),
            });

            var button = new Button
            {
                Content = content,
                Style = (Style)FindResource("GhostButton"),
                Tag = "20",
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 12, 12),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top,
                ToolTip = selected ? "Dieses Design ist gewählt" : $"„{theme.Name}“ wählen",
            };
            var id = theme.Id;
            button.Click += (_, _) => ChooseTheme(id);
            ThemePanel.Children.Add(button);
        }

        BackdropPanel.Visibility = ThemeManager.Get(chosen).Glass ? Visibility.Visible : Visibility.Collapsed;
        BuildPaletteOptions(chosen == ThemeManager.Material3Id);

        var palette = Material3Palettes.Get(_main.Settings.M3Palette);
        bool themePending = chosen != ThemeManager.ActiveId;
        bool palettePending = !themePending && chosen == ThemeManager.Material3Id && palette.Id != Material3Palettes.ActiveId;
        RestartBar.Visibility = themePending || palettePending ? Visibility.Visible : Visibility.Collapsed;
        RestartText.Text = themePending
            ? $"„{ThemeManager.Get(chosen).Name}“ ist nach einem Neustart aktiv. Sounds, Hotkeys und Einstellungen bleiben erhalten."
            : palettePending
                ? $"Die Farbpalette „{palette.Name}“ ist nach einem Neustart aktiv."
                : "";
    }

    /// <summary>Runde Farbmuster für die Paletten von „Material 3 Expressive“: Akzentfarbe mit Container-Farbe als Rand.</summary>
    private void BuildPaletteOptions(bool visible)
    {
        PalettePanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PaletteSwatches.Children.Clear();
        if (!visible) return;

        var chosen = Material3Palettes.Get(_main.Settings.M3Palette).Id;
        var accent = (Brush)FindResource("AccentBrush");
        foreach (var palette in Material3Palettes.All)
        {
            bool selected = palette.Id == chosen;
            var swatch = new Grid { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center };
            swatch.Children.Add(new Ellipse
            {
                Stroke = selected ? accent : Brushes.Transparent, StrokeThickness = 2,
            });
            swatch.Children.Add(new Ellipse { Margin = new Thickness(5), Fill = new SolidColorBrush(palette.AccentContainer) });
            swatch.Children.Add(new Ellipse { Margin = new Thickness(11), Fill = new SolidColorBrush(palette.Accent) });

            var content = new StackPanel { Width = 64 };
            content.Children.Add(swatch);
            content.Children.Add(new TextBlock
            {
                Text = palette.Name, FontSize = 12, Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            });

            var button = new Button
            {
                Content = content,
                Style = (Style)FindResource("GhostButton"),
                Tag = "16",
                Padding = new Thickness(6, 8, 6, 8),
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = selected ? "Diese Farbpalette ist gewählt" : $"Farbpalette „{palette.Name}“ wählen",
            };
            var id = palette.Id;
            button.Click += (_, _) => ChoosePalette(id);
            PaletteSwatches.Children.Add(button);
        }
    }

    private void ChoosePalette(string id)
    {
        if (_main.Settings.M3Palette == id) return;
        _main.Settings.M3Palette = id;
        _main.SaveNow();
        BuildThemeOptions();
    }

    private void BackdropCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BackdropCombo.SelectedIndex < 0) return;
        _main.SetWindowBackdrop(BackdropCombo.SelectedIndex == 1 ? Models.WindowBackdrop.Mica : Models.WindowBackdrop.Acrylic);
        if (ThemeManager.Active.Glass) Backdrop.Apply(this); // Einstellungsfenster gleich mit umstellen
    }

    private void TintSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _main.SetBackdropTint(e.NewValue);
        if (Backdrop.IsGlass) Background = Backdrop.TintBrush();
    }

    private void ChooseTheme(string id)
    {
        if (_main.Settings.Theme == id) return;
        _main.Settings.Theme = id;
        _main.SaveNow();
        BuildThemeOptions();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        RestartRequested = true;
        Close();
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Mini-Hauptfenster: Titel mit Knopf, Karte mit Lautstärkeregler und Schalter, zwei Sound-Zeilen.</summary>
    private static FrameworkElement BuildPreview(ThemePreview p, bool glass)
    {
        Brush B(Color c) => new SolidColorBrush(c);
        CornerRadius R(double r, double height) => new(r < 0 ? height / 2 : r);

        var root = new StackPanel();

        // Kopfzeile: Titel + Primärknopf
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var add = new Border
        {
            Background = B(p.Accent), CornerRadius = R(p.ButtonRadius, 18), Height = 18, Padding = new Thickness(9, 0, 9, 0),
            Child = new TextBlock { Text = "+ Sounds", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = B(p.OnAccent), VerticalAlignment = VerticalAlignment.Center },
        };
        DockPanel.SetDock(add, Dock.Right);
        header.Children.Add(add);
        header.Children.Add(new TextBlock { Text = "Soundboard", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = B(p.Title), VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(header);

        // Karte: Lautstärke + Schalter
        var slider = new Grid { Height = 12, VerticalAlignment = VerticalAlignment.Center };
        slider.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        slider.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var filled = new Border { Background = B(p.Accent), CornerRadius = new CornerRadius(3), Height = p.ButtonRadius < 0 ? 8 : 3, Margin = new Thickness(0, 0, 2, 0) };
        var rest = new Border { Background = B(p.Track), CornerRadius = new CornerRadius(3), Height = p.ButtonRadius < 0 ? 8 : 3, Margin = new Thickness(2, 0, 0, 0) };
        Grid.SetColumn(rest, 1);
        slider.Children.Add(filled);
        slider.Children.Add(rest);

        var toggle = new Border
        {
            Width = 26, Height = 15, CornerRadius = new CornerRadius(7.5), Background = B(p.Accent), Margin = new Thickness(12, 0, 0, 0),
            Child = new Ellipse { Width = 11, Height = 11, Fill = B(p.OnAccent), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 2, 0) },
        };
        var cardRow = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right);
        cardRow.Children.Add(toggle);
        cardRow.Children.Add(slider);
        root.Children.Add(new Border
        {
            Background = B(p.Card), BorderBrush = B(p.CardBorder), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(p.CardRadius), Padding = new Thickness(10, 9, 10, 9), Margin = new Thickness(0, 0, 0, 8),
            Child = cardRow,
        });

        // Zwei Sound-Zeilen
        foreach (var width in new[] { 70.0, 52.0 })
        {
            var row = new DockPanel { Margin = new Thickness(2, 2, 2, 4) };
            var play = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = B(p.PlayBackground),
                Child = new TextBlock { Text = "▶", FontSize = 7, Foreground = B(p.PlayForeground), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var key = new Border { Width = 40, Height = 12, CornerRadius = new CornerRadius(p.KeyRadius), Background = B(p.Card), BorderBrush = B(p.CardBorder), BorderThickness = new Thickness(1) };
            DockPanel.SetDock(play, Dock.Left);
            DockPanel.SetDock(key, Dock.Right);
            row.Children.Add(play);
            row.Children.Add(key);
            row.Children.Add(new Border { Width = width, Height = 5, CornerRadius = new CornerRadius(2.5), Background = B(p.Muted), Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            root.Children.Add(row);
        }

        var preview = new Border
        {
            Background = B(p.Background), CornerRadius = new CornerRadius(p.CardRadius + 4), Padding = new Thickness(12),
            Height = 150, Child = root,
        };
        if (!glass) return preview;

        // Glas: angedeuteter, verschwommener Desktop unter einer dunklen Tönung
        preview.Background = new SolidColorBrush(Color.FromArgb(0xA0, p.Background.R, p.Background.G, p.Background.B));
        var desktop = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        desktop.GradientStops.Add(new GradientStop(Color.FromRgb(0x2B, 0x4C, 0x7E), 0));
        desktop.GradientStops.Add(new GradientStop(Color.FromRgb(0x6A, 0x3D, 0x7A), 0.55));
        desktop.GradientStops.Add(new GradientStop(Color.FromRgb(0x1F, 0x6B, 0x6B), 1));
        return new Border { Background = desktop, CornerRadius = preview.CornerRadius, Child = preview };
    }
}
