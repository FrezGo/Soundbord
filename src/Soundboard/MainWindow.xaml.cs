using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using Soundboard.Audio;
using Soundboard.Dialogs;
using Soundboard.Hotkeys;
using Soundboard.Imaging;
using Soundboard.Models;
using Soundboard.Online;
using Soundboard.Remote;
using Soundboard.Themes;

namespace Soundboard;

public partial class MainWindow : Window
{
    private readonly AudioEngine _engine = new();
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _playingTimer;
    private GlobalHotkeyManager? _hotkeys;
    private readonly RemoteServer _remote;
    private bool _loading = true;

    public MainWindow()
    {
        _settings = SettingsStore.Load(); // vor InitializeComponent, weil Slider-Events darauf zugreifen
        InitializeComponent();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Save(); };
        _playingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _playingTimer.Tick += (_, _) => UpdatePlayingState();

        InitBoards();
        ApplySoundView(_settings.SoundView);

        MasterSlider.Value = _settings.MasterVolume;
        SendSoundsCheck.IsChecked = _settings.SendSoundsToDiscord;
        _engine.SendSoundsToCable = _settings.SendSoundsToDiscord;
        _engine.MasterVolume = (float)_settings.MasterVolume;
        _engine.MicVolume = (float)_settings.MicVolume;
        // Durchscheinend nur im Design „Acrylic“, alle anderen Designs sind deckend.
        Backdrop.Kind = ThemeManager.Active.Glass ? _settings.WindowBackdrop : WindowBackdrop.Solid;
        Backdrop.Tint = Math.Clamp(_settings.BackdropTint, 0.2, 0.95);
        _engine.VoiceEffect = _settings.VoiceEffect;
        AutotuneSlider.Maximum = AutotuneLevel.All.Length - 1;
        AutotuneSlider.Value = AutotuneLevel.Clamp(_settings.AutotuneLevel);
        ApplyAutotuneLevel();
        BuildEffectButtons();
        SetupDevicesOnFirstRun();
        UpdateStopHotkeyButton();

        _remote = new RemoteServer(Dispatcher, RemoteSounds, PlayById, StopAll, RemoteImage);

        _loading = false;
        ApplyAudio();
        Startup.Autostart.Apply(_settings.StartWithWindows); // Eintrag aktuell halten (z. B. neuer Pfad)
        if (Startup.Autostart.LaunchedAtLogin) WindowState = WindowState.Minimized; // beim Anmelden nur in der Taskleiste
        Loaded += (_, _) => FadeIn();
        InitUpdates();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyBackdrop();
        if (ThemeManager.Active.Glass && Backdrop.IsSupported && !Backdrop.TransparencyEnabled)
            SetStatus("Das Fenster bleibt deckend, weil in Windows die Transparenzeffekte aus sind (Einstellungen › Personalisierung › Farben).", StatusKind.Warning);
        _hotkeys = new GlobalHotkeyManager(this);
        RegisterHotkeys();
        StartRemote();
    }

    protected override void OnClosed(EventArgs e)
    {
        _remote.Dispose();
        _playingTimer.Stop();
        _saveTimer.Stop();
        Save();
        _hotkeys?.Dispose();
        _engine.Dispose();
        base.OnClosed(e);
    }

    // ---------- Geräte ----------
    // Die Auswahl selbst passiert im Einstellungsfenster (SettingsWindow); hier werden die gespeicherten Geräte angewendet.

    internal AppSettings Settings => _settings;

    /// <summary>Probleme beim letzten Anwenden der Geräte (für das Einstellungsfenster).</summary>
    internal IReadOnlyList<string> AudioWarnings { get; private set; } = Array.Empty<string>();

    private void SetupDevicesOnFirstRun()
    {
        if (!_settings.FirstRun) return;
        // Erste Einrichtung: VB-CABLE automatisch erkennen, Standard-Kopfhörer und -Mikrofon vorwählen.
        var render = AudioEngine.GetDevices(DataFlow.Render);
        _settings.CableDeviceId = render.FirstOrDefault(d => d.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))?.Id;
        _settings.MonitorDeviceId = AudioEngine.GetDefaultDeviceId(DataFlow.Render, Role.Multimedia);
        _settings.MicDeviceId = AudioEngine.GetDefaultDeviceId(DataFlow.Capture, Role.Communications);
        _settings.FirstRun = false;
        if (_settings.CableDeviceId == null)
            SetStatus("Kein „CABLE Input“ gefunden. Installiere VB-CABLE (siehe README), damit Discord die Sounds hört. Bis dahin hörst nur du sie.", StatusKind.Warning);
    }

    /// <summary>Wendet die gespeicherten Geräte an. Liefert Warnungen zurück, die auch das Einstellungsfenster anzeigt.</summary>
    internal IReadOnlyList<string> ApplyAudio()
    {
        if (_loading) return Array.Empty<string>();
        ScheduleSave();

        bool micOn = _settings.MicPassthrough;
        var mic = _settings.MicDeviceId == null ? null
            : AudioEngine.GetDevices(DataFlow.Capture).FirstOrDefault(d => d.Id == _settings.MicDeviceId);

        var warnings = new List<string>();
        if (micOn && mic != null && mic.Name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("„CABLE Output“ ist kein echtes Mikrofon (Rückkopplung). Bitte dein richtiges Mikrofon wählen.");
            micOn = false;
        }

        warnings.AddRange(_engine.Configure(_settings.CableDeviceId, _settings.MonitorDeviceId, _settings.MicDeviceId, micOn, (float)_settings.MicVolume));

        AudioWarnings = warnings;
        // Punkt am Zahnrad: in den Einstellungen gibt es etwas zu tun.
        SettingsBadge.Visibility = _settings.CableDeviceId == null || warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (warnings.Count > 0) SetStatus(string.Join("  ", warnings), StatusKind.Warning);
        else if (_settings.CableDeviceId != null) SetStatus("Bereit", StatusKind.Ok);
        return warnings;
    }

    // ---------- Fensterhintergrund (Design „Acrylic“: Acrylic oder Mica) ----------

    /// <summary>
    /// Durchscheinend: der Glasrahmen von Windows reicht über das ganze Fenster und Windows zeichnet die echten
    /// Minimieren/Maximieren/Schließen-Knöpfe (inkl. Andock-Layouts). Deckend: eigene Knöpfe wie bisher.
    /// </summary>
    private void ApplyBackdrop()
    {
        bool glass = Backdrop.IsGlass;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
        {
            CaptionHeight = 36,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = glass ? new Thickness(-1) : new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = glass,
        });
        CaptionButtons.Visibility = glass ? Visibility.Collapsed : Visibility.Visible;
        Backdrop.Apply(this, extendFrame: false);
        DarkTitleBar.RoundCorners(this);
    }

    /// <summary>Acrylic ↔ Mica. Wirkt sofort, wenn das Design „Acrylic“ läuft, sonst nach dem Neustart.</summary>
    internal void SetWindowBackdrop(WindowBackdrop kind)
    {
        _settings.WindowBackdrop = kind;
        ScheduleSave();
        if (!ThemeManager.Active.Glass) return;
        Backdrop.Kind = kind;
        ApplyBackdrop();
    }

    internal void SetBackdropTint(double value)
    {
        _settings.BackdropTint = value;
        Backdrop.Tint = value;
        if (Backdrop.IsGlass) Background = Backdrop.TintBrush();
        ScheduleSave();
    }

    private void SendSoundsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = SendSoundsCheck.IsChecked == true;
        _settings.SendSoundsToDiscord = on;
        _engine.SendSoundsToCable = on;
        ScheduleSave();
        SetStatus(on ? "Sounds gehen wieder an Discord." : "Sounds hörst jetzt nur du, Discord hört sie nicht.", StatusKind.Ok);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void OpenSettings()
    {
        var window = new SettingsWindow(this);
        window.ShowDialog();
        if (window.RestartRequested)
        {
            SaveNow();
            ThemeManager.Restart(this); // anderes Design: App neu starten
        }
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        // Strg + , öffnet die Einstellungen (wie in vielen Apps)
        if (e.Key == System.Windows.Input.Key.OemComma && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            e.Handled = true;
            OpenSettings();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private void EffectsToggle_Click(object sender, RoutedEventArgs e) =>
        ShowSection(EffectsPanel, EffectsChevron, EffectsPanel.Visibility != Visibility.Visible);

    /// <summary>Auf-/Zuklappen eines Bereichs der Audio-Karte; startet eingeklappt, damit mehr Platz für Sounds bleibt.</summary>
    private void ShowSection(FrameworkElement panel, TextBlock chevron, bool show)
    {
        chevron.Text = show ? "▴" : "▾";
        if (!show)
        {
            panel.Visibility = Visibility.Collapsed;
            return;
        }
        if (panel.Visibility == Visibility.Visible) return;
        panel.Visibility = Visibility.Visible;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ease });
        if (panel.RenderTransform is not TranslateTransform) panel.RenderTransform = new TranslateTransform();
        panel.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ease });
    }

    private void MasterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _engine.MasterVolume = (float)e.NewValue;
        _settings.MasterVolume = e.NewValue;
        if (!_loading) ScheduleSave();
    }

    internal void SetMicVolume(double value)
    {
        _engine.MicVolume = (float)value;
        _settings.MicVolume = value;
        ScheduleSave();
    }

    // ---------- Sounds ----------

    private void AddItem(SoundItem item)
    {
        HookSound(item);
        _board.Sounds.Add(item);
    }

    /// <summary>Speichert bei Änderungen und lädt den Sound vor (gilt für Sounds aller Boards, deren Hotkeys aktiv sind).</summary>
    private void HookSound(SoundItem item)
    {
        item.PropertyChanged += (_, _) => ScheduleSave();
        _engine.Preload(item.FilePath);
    }

    private void AddFiles(IEnumerable<string> files)
    {
        int added = 0;
        foreach (var file in files.Where(AudioFormats.IsSupported))
        {
            if (_board.Sounds.Any(s => string.Equals(s.FilePath, file, StringComparison.OrdinalIgnoreCase))) continue;
            AddItem(new SoundItem { Name = Path.GetFileNameWithoutExtension(file), FilePath = file, Volume = 1.0 });
            added++;
        }
        SetStatus(added > 0 ? $"{added} Sound(s) hinzugefügt. Klicke auf „Hotkey festlegen…“, um Tasten zuzuweisen." : "Keine neuen unterstützten Audiodateien gefunden.");
        ScheduleSave();
    }

    private void AddSounds_Click(object sender, RoutedEventArgs e)
    {
        var pattern = string.Join(";", AudioFormats.Extensions.Select(x => "*" + x));
        var dialog = new OpenFileDialog
        {
            Title = "Sounds hinzufügen",
            Multiselect = true,
            Filter = $"Audiodateien ({pattern})|{pattern}|Alle Dateien (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true) AddFiles(dialog.FileNames);
    }

    private void YouTube_Click(object sender, RoutedEventArgs e) =>
        new YouTubeWindow(this, _settings, AddYouTubeSound).ShowDialog();

    /// <param name="trim">Lange Clips gleich im Zuschneide-Editor öffnen.</param>
    /// <returns>true, wenn der Sound neu ist.</returns>
    private bool AddYouTubeSound(string name, string path, bool trim)
    {
        if (_board.Sounds.Any(s => string.Equals(s.FilePath, path, StringComparison.OrdinalIgnoreCase))) return false;
        var item = new SoundItem { Name = name, FilePath = path, Volume = 1.0 };
        AddItem(item);
        SetStatus($"„{name}“ von YouTube hinzugefügt. Klicke auf „Hotkey festlegen…“, um eine Taste zuzuweisen.", StatusKind.Ok);
        ScheduleSave();
        if (trim)
        {
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? this;
            if (TrimWindow.Edit(owner, _engine, item)) ScheduleSave();
        }
        return true;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        if (TryDropImage(e, paths)) return;
        // Geteilte Boards (.soundboard) werden importiert.
        var boards = paths.Where(p => File.Exists(p) && IsBoardFile(p)).ToList();
        foreach (var file in boards) ImportBoardFile(file);
        paths = paths.Except(boards).ToArray();
        // Ordner werden zu Zufallsgruppen, Dateien zu einzelnen Sounds.
        foreach (var folder in paths.Where(Directory.Exists)) AddGroupFolder(folder);
        var files = paths.Where(File.Exists).ToList();
        if (files.Count > 0) AddFiles(files);
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } item) Play(item);
    }

    /// <summary>Klick auf eine freie Stelle der Kachel spielt den Sound (Buttons darin behandeln ihre Klicks selbst).</summary>
    private void Tile_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ItemOf(sender) is { } item) Play(item);
    }

    // ---------- Ansicht: Liste / Raster ----------

    private void ListView_Click(object sender, RoutedEventArgs e) => SetSoundView(SoundView.List);
    private void GridView_Click(object sender, RoutedEventArgs e) => SetSoundView(SoundView.Grid);

    private void SetSoundView(SoundView view)
    {
        if (_settings.SoundView == view) return;
        _settings.SoundView = view;
        ApplySoundView(view);
        ScheduleSave();
    }

    private void ApplySoundView(SoundView view)
    {
        bool grid = view == SoundView.Grid;
        ListScroller.Visibility = grid ? Visibility.Collapsed : Visibility.Visible;
        GridScroller.Visibility = grid ? Visibility.Visible : Visibility.Collapsed;

        // Bearbeiten gibt es nur in der Liste; das Raster ist zum Abspielen da.
        EditButton.Visibility = grid ? Visibility.Collapsed : Visibility.Visible;
        if (grid) IsEditing = false;

        // Aktive Ansicht: dunkle Fläche mit Rand, inaktive: nur Text (Ghost). Beide mit gut lesbarer Schrift.
        // Wichtig: nie Style = null setzen, sonst greift der helle Windows-Standardstil statt des dunklen Themes.
        var active = (Style)FindResource("SegmentActiveButton");
        // Nicht gewählt: je nach Position in der Gruppe (Material 3 rundet nur die Außenecken)
        ListViewButton.Style = grid ? (Style)FindResource("SegmentButtonFirst") : active;
        GridViewButton.Style = grid ? active : (Style)FindResource("SegmentButtonLast");

        var shown = grid ? GridScroller : ListScroller;
        shown.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ease });
    }

    private ItemsControl ActiveSoundList => _settings.SoundView == SoundView.Grid ? SoundGrid : SoundList;

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        _board.Sounds.Remove(item);
        _engine.Invalidate(item.FilePath);
        ReleaseImage(item.ImagePath);
        RegisterHotkeys();
        ScheduleSave();
    }

    private void Trim_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        if (!File.Exists(item.FilePath))
        {
            SetStatus($"„{item.Name}“: Datei nicht gefunden.", StatusKind.Warning);
            return;
        }
        _engine.Stop(KeyOf(item));
        if (TrimWindow.Edit(this, _engine, item))
        {
            SetStatus(item.IsTrimmed
                ? $"„{item.Name}“ zugeschnitten: {SoundItem.FormatSeconds(item.TrimStart)} bis {(item.TrimEnd > 0 ? SoundItem.FormatSeconds(item.TrimEnd) : "Ende")}."
                : $"„{item.Name}“ spielt wieder komplett.", StatusKind.Ok);
            ScheduleSave();
        }
        UpdatePlayingState();
    }

    private void StopAll_Click(object sender, RoutedEventArgs e) => StopAll();

    private void StopAll()
    {
        _engine.StopAll();
        UpdatePlayingState();
    }

    private static string KeyOf(SoundItem item) => "sound:" + item.FilePath;

    /// <summary>Spielt einen Sound ab, oder stoppt ihn, wenn er schon läuft und „Nochmal drücken stoppt“ an ist.</summary>
    private void Play(SoundItem item)
    {
        var key = KeyOf(item);
        if (_settings.ToggleToStop && _engine.Stop(key))
        {
            UpdatePlayingState();
            return;
        }

        try
        {
            _engine.Play(item.FilePath, (float)item.Volume, key, item.TrimStart, item.TrimEnd);
            Flash(item);
            UpdatePlayingState();
        }
        catch (Exception ex)
        {
            SetStatus($"„{item.Name}“ konnte nicht abgespielt werden: {ex.Message}", StatusKind.Warning);
        }
    }

    // ---------- Handy-Fernbedienung ----------

    private void StartRemote()
    {
        _settings.RemoteToken ??= RemoteServer.NewToken();
        _remote.Token = _settings.RemoteToken;
        if (_settings.RemoteEnabled && _remote.TryStart(_settings.RemotePort) is { } error)
            SetStatus(error, StatusKind.Warning);
    }

    private void Remote_Click(object sender, RoutedEventArgs e) =>
        new RemoteWindow(this, _remote, _settings, ScheduleSave).ShowDialog();

    /// <summary>Das Handy zeigt die Sounds aller Boards, das aktuelle zuerst.</summary>
    private IReadOnlyList<RemoteSound> RemoteSounds()
    {
        bool several = _settings.Boards.Count > 1;
        return _settings.Boards.OrderBy(b => b == _board ? 0 : 1)
            .SelectMany(b => b.Sounds.Select(s => new RemoteSound(
                RemoteServer.IdFor(s.FilePath), several ? $"{s.Name} · {b.Name}" : s.Name, s.Hotkey?.ToString(),
                s.ImagePath == null ? null : RemoteServer.IdFor(s.ImagePath), s.IsPlaying)))
            .DistinctBy(s => s.Id)
            .ToList();
    }

    /// <summary>Verkleinertes Kachelbild fürs Handy.</summary>
    private byte[]? RemoteImage(string id)
    {
        var item = AllSounds.FirstOrDefault(s => RemoteServer.IdFor(s.FilePath) == id);
        return SoundImages.RemoteJpeg(item?.ImagePath);
    }

    private void PlayById(string id)
    {
        var item = AllSounds.FirstOrDefault(s => RemoteServer.IdFor(s.FilePath) == id);
        if (item != null) Play(item);
    }

    // ---------- Hotkeys ----------

    private void SetHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        if (!CaptureHotkey(item.Name, out var hotkey)) return;

        if (hotkey != null) ReleaseHotkey(hotkey.Value);
        item.Hotkey = hotkey;
        RegisterHotkeys();
        ScheduleSave();
    }

    private void StopHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (!CaptureHotkey("Alles stoppen", out var hotkey)) return;
        if (hotkey != null) ReleaseHotkey(hotkey.Value, everywhere: true);
        _settings.StopHotkey = hotkey;
        UpdateStopHotkeyButton();
        RegisterHotkeys();
        ScheduleSave();
    }

    /// <returns>false bei Abbruch. hotkey == null heißt "Hotkey entfernen".</returns>
    private bool CaptureHotkey(string target, out Hotkey? hotkey)
    {
        hotkey = null;
        _hotkeys?.UnregisterAll(); // sonst fängt der bestehende Hotkey den Tastendruck ab
        var dialog = new HotkeyCaptureWindow(this, target);
        bool ok = dialog.ShowDialog() == true;
        if (ok) hotkey = dialog.Cleared ? null : dialog.Result;
        else RegisterHotkeys();
        return ok;
    }

    private void RegisterHotkeys()
    {
        if (_hotkeys == null) return;
        _hotkeys.UnregisterAll();
        var failed = new List<string>();

        var doubled = new List<string>();
        var used = new HashSet<Hotkey>();

        // Stopp und Stimmeffekte gelten immer.
        if (_settings.StopHotkey is { } stop && used.Add(stop) && !_hotkeys.Register(stop, StopAll))
            failed.Add($"{stop} (Stopp)");

        foreach (var entry in _settings.EffectHotkeys)
        {
            var effect = entry.Effect;
            if (!used.Add(entry.Hotkey)) continue;
            if (!_hotkeys.Register(entry.Hotkey, () => ToggleVoiceEffect(effect)))
                failed.Add($"{entry.Hotkey} (Effekt {VoiceEffects.DisplayName(effect)})");
        }

        // Global: alle Boards, das offene zuerst (es gewinnt, falls eine Taste aus der Pro-Board-Zeit doppelt belegt ist).
        // Pro Board: nur das offene Board.
        var boards = _settings.HotkeysAllBoards
            ? new[] { _board }.Concat(_settings.Boards.Where(b => b != _board))
            : new[] { _board };

        foreach (var board in boards)
        {
            foreach (var item in board.Sounds.Where(s => s.Hotkey != null))
            {
                var current = item;
                if (!used.Add(item.Hotkey!.Value)) { doubled.Add($"{item.Hotkey} ({item.Name})"); continue; }
                if (!_hotkeys.Register(item.Hotkey!.Value, () => Play(current)))
                    failed.Add($"{item.Hotkey} ({item.Name})");
            }
            foreach (var group in board.Groups.Where(g => g.Hotkey != null))
            {
                var current = group;
                if (!used.Add(group.Hotkey!.Value)) { doubled.Add($"{group.Hotkey} ({group.Name})"); continue; }
                if (!_hotkeys.Register(group.Hotkey!.Value, () => PlayGroup(current)))
                    failed.Add($"{group.Hotkey} ({group.Name})");
            }
        }

        if (failed.Count > 0)
            SetStatus("Diese Hotkeys sind schon von einem anderen Programm belegt: " + string.Join(", ", failed), StatusKind.Warning);
        else if (doubled.Count > 0)
            SetStatus("Diese Hotkeys sind mehrfach belegt und gerade inaktiv: " + string.Join(", ", doubled), StatusKind.Warning);
    }

    private void UpdateStopHotkeyButton() =>
        StopHotkeyButton.Content = _settings.StopHotkey?.ToString() ?? "Hotkey festlegen…";

    // ---------- Stimmeffekte ----------

    private void SetVoiceEffect(VoiceEffect effect)
    {
        _engine.VoiceEffect = effect;
        _settings.VoiceEffect = effect;
        BuildEffectButtons();
        ScheduleSave();

        if (!_settings.MicPassthrough || _settings.CableDeviceId == null)
            SetStatus("Stimmeffekte wirken nur, wenn ein Discord-Ausgang gewählt und „Mikrofon mitsenden“ an ist.", StatusKind.Warning);
        else
            SetStatus(effect == VoiceEffect.None ? "Stimmeffekt aus." : $"Stimmeffekt: {VoiceEffects.DisplayName(effect)}", StatusKind.Ok);
    }

    /// <summary>Hotkey: Effekt einschalten, nochmal drücken schaltet zurück auf normal.</summary>
    private void ToggleVoiceEffect(VoiceEffect effect) =>
        SetVoiceEffect(_engine.VoiceEffect == effect ? VoiceEffect.None : effect);

    private void AutotuneSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        ApplyAutotuneLevel();
        ScheduleSave();
    }

    private void ApplyAutotuneLevel()
    {
        int index = AutotuneLevel.Clamp((int)Math.Round(AutotuneSlider.Value));
        var level = AutotuneLevel.All[index];
        _engine.AutotuneLevelIndex = index;
        _settings.AutotuneLevel = index;
        AutotuneName.Text = level.Name;
        AutotuneHint.Text = $"{level.Semitones} {(level.Semitones == 1 ? "Halbton" : "Halbtöne")} pro Sprung, {level.Hint}";
    }

    private void SetEffectHotkey(VoiceEffect effect)
    {
        if (!CaptureHotkey("Stimmeffekt „" + VoiceEffects.DisplayName(effect) + "“", out var hotkey)) return;

        _settings.EffectHotkeys.RemoveAll(h => h.Effect == effect || h.Hotkey == hotkey);
        if (hotkey is { } key)
        {
            ReleaseHotkey(key, everywhere: true);
            _settings.EffectHotkeys.Add(new EffectHotkey { Effect = effect, Hotkey = key });
        }
        BuildEffectButtons();
        RegisterHotkeys();
        ScheduleSave();
    }

    /// <summary>Eine Taste pro Effekt; der aktive ist weiß hervorgehoben, darunter steht sein Hotkey.</summary>
    private void BuildEffectButtons()
    {
        var active = _engine.VoiceEffect;
        var text = (Brush)FindResource("TextBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var onAccent = (Brush)FindResource("OnAccentBrush");
        var subtle = (Brush)FindResource("SubtleBrush");

        EffectsInfo.Text = active == VoiceEffect.None ? "aus" : VoiceEffects.DisplayName(active);
        AutotunePanel.Visibility = active == VoiceEffect.Autotune ? Visibility.Visible : Visibility.Collapsed;
        EffectPanel.Children.Clear();
        foreach (var effect in VoiceEffects.All)
        {
            bool on = effect == active;
            var hotkey = _settings.EffectHotkeys.FirstOrDefault(h => h.Effect == effect)?.Hotkey;

            var content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = VoiceEffects.DisplayName(effect),
                Foreground = on ? onAccent : text,
                FontWeight = on ? FontWeights.SemiBold : FontWeights.Medium,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            content.Children.Add(new TextBlock
            {
                Text = hotkey?.ToString() ?? "kein Hotkey",
                Foreground = on ? onAccent : (hotkey == null ? subtle : muted),
                Opacity = on ? 0.7 : 1,
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            var button = new Button
            {
                Content = content,
                MinWidth = 104,
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 8),
                ToolTip = VoiceEffects.Description(effect) + "\nRechtsklick: Hotkey festlegen",
            };
            if (on) button.Style = (Style)FindResource("PrimaryButton");
            button.Click += (_, _) => SetVoiceEffect(effect);
            button.MouseRightButtonUp += (_, e) => { e.Handled = true; SetEffectHotkey(effect); };
            EffectPanel.Children.Add(button);
        }
    }

    internal void SetToggleToStop(bool on)
    {
        _settings.ToggleToStop = on;
        ScheduleSave();
    }

    internal void SetStartWithWindows(bool on)
    {
        _settings.StartWithWindows = on;
        ScheduleSave();
        if (!Startup.Autostart.Apply(on, reenable: on))
            SetStatus("Autostart konnte nicht geändert werden (kein Zugriff auf die Registry).", StatusKind.Warning);
        else
            SetStatus(on ? "Soundboard startet jetzt mit Windows." : "Soundboard startet nicht mehr mit Windows.", StatusKind.Ok);
    }

    internal void SetHotkeysAllBoards(bool on)
    {
        if (_settings.HotkeysAllBoards == on) return;
        _settings.HotkeysAllBoards = on;
        RegisterHotkeys();
        ScheduleSave();
        if (_settings.HotkeysAllBoards)
            SetStatus("Die Hotkeys aller Boards sind jetzt aktiv.", StatusKind.Ok);
        else
            SetStatus("Jetzt sind nur die Hotkeys des offenen Boards aktiv.", StatusKind.Ok);
    }

    /// <summary>Setzt ▶/■ auf den Play-Buttons. Der Timer läuft nur, solange etwas spielt.</summary>
    private void UpdatePlayingState()
    {
        bool any = false;
        foreach (var s in AllSounds) any |= s.IsPlaying = _engine.IsPlaying(KeyOf(s));
        foreach (var g in AllGroups) any |= g.IsPlaying = _engine.IsPlaying(GroupKeyOf(g));
        if (any) _playingTimer.Start(); else _playingTimer.Stop();
    }

    // ---------- Hilfen ----------

    private static SoundItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as SoundItem;

    private void UpdateEmptyHint()
    {
        EmptyHint.Visibility = _board.Sounds.Count == 0 && _board.Groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = _board.Sounds.Count == 1 ? "1 Sound" : $"{_board.Sounds.Count} Sounds";
    }

    // ---------- Animationen ----------

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    private enum StatusKind { Info, Ok, Warning }

    private void SetStatus(string text, StatusKind kind = StatusKind.Info)
    {
        StatusText.Text = text;
        StatusDot.Fill = (Brush)FindResource(kind switch
        {
            StatusKind.Ok => "OkBrush",
            StatusKind.Warning => "WarnBrush",
            _ => "SubtleBrush",
        });
        StatusText.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    // ---------- Eigene Titelleiste ----------

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    /// <summary>Freie Fläche der Kopfzeile: ziehen verschiebt (inkl. Andocken an den Bildschirmrand), Doppelklick maximiert.</summary>
    private void Header_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Klicks auf Knöpfe nicht abfangen
        for (var d = e.OriginalSource as DependencyObject; d != null && d != sender; d = VisualTreeHelper.GetParent(d))
            if (d is System.Windows.Controls.Primitives.ButtonBase) return;
        if (e.ClickCount == 2) { Maximize_Click(sender, e); return; }
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    /// <summary>Maximiert ragt das Fenster ein paar Pixel über den Bildschirm hinaus; der Rand gleicht das aus.</summary>
    private void Window_StateChanged(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        var border = SystemParameters.WindowResizeBorderThickness;
        Shell.Margin = max ? new Thickness(border.Left + 4, border.Top + 4, border.Right + 4, border.Bottom + 4) : new Thickness(0);
        MaximizeButton.Content = max ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = max ? "Wiederherstellen" : "Maximieren";
    }

    /// <summary>Weiches Einblenden des Fensterinhalts beim Start.</summary>
    private void FadeIn()
    {
        var duration = TimeSpan.FromMilliseconds(400);
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
        if (Root.RenderTransform is TranslateTransform move)
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, duration) { EasingFunction = Ease });
    }

    /// <summary>Lässt die Zeile eines Sounds kurz aufleuchten, auch wenn er per Hotkey ausgelöst wurde.</summary>
    private void Flash(object item, ItemsControl? list = null)
    {
        if ((list ?? ActiveSoundList).ItemContainerGenerator.ContainerFromItem(item) is not ContentPresenter container) return;
        if (VisualTreeHelper.GetChildrenCount(container) == 0 || VisualTreeHelper.GetChild(container, 0) is not Border row) return;
        if (row.Child is not Grid grid || grid.Children.Count == 0 || grid.Children[0] is not Border layer) return;

        layer.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = Ease });
    }

    private void ScheduleSave()
    {
        if (_loading) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Speichert sofort, z. B. vor einem Neustart für ein anderes Design.</summary>
    internal void SaveNow()
    {
        _saveTimer.Stop();
        Save();
    }

    private void Save()
    {
        try
        {
            _settings.ActiveBoard = Math.Max(0, _settings.Boards.IndexOf(_board));
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            SetStatus("Einstellungen konnten nicht gespeichert werden: " + ex.Message, StatusKind.Warning);
        }
    }
}
