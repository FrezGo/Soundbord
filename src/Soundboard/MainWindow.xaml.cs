using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using Soundboard.Audio;
using Soundboard.Hotkeys;
using Soundboard.Models;

namespace Soundboard;

public partial class MainWindow : Window
{
    private static readonly AudioDevice Off = new(null, "(aus)");

    private readonly ObservableCollection<SoundItem> _sounds = new();
    private readonly AudioEngine _engine = new();
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _saveTimer;
    private GlobalHotkeyManager? _hotkeys;
    private bool _loading = true;

    public MainWindow()
    {
        _settings = SettingsStore.Load(); // vor InitializeComponent, weil Slider-Events darauf zugreifen
        InitializeComponent();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Save(); };

        foreach (var sound in _settings.Sounds) AddItem(sound);
        SoundList.ItemsSource = _sounds;
        _sounds.CollectionChanged += (_, _) => UpdateEmptyHint();
        UpdateEmptyHint();

        MasterSlider.Value = _settings.MasterVolume;
        MicSlider.Value = _settings.MicVolume;
        MicCheck.IsChecked = _settings.MicPassthrough;
        _engine.MasterVolume = (float)_settings.MasterVolume;
        LoadDevices();
        UpdateStopHotkeyButton();

        _loading = false;
        ApplyAudio();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hotkeys = new GlobalHotkeyManager(this);
        RegisterHotkeys();
    }

    protected override void OnClosed(EventArgs e)
    {
        _saveTimer.Stop();
        Save();
        _hotkeys?.Dispose();
        _engine.Dispose();
        base.OnClosed(e);
    }

    // ---------- Geräte ----------

    private void LoadDevices()
    {
        var render = AudioEngine.GetDevices(DataFlow.Render);
        var capture = AudioEngine.GetDevices(DataFlow.Capture);

        var cableList = new List<AudioDevice> { Off };
        cableList.AddRange(render);
        CableCombo.ItemsSource = cableList;

        var monitorList = new List<AudioDevice> { Off };
        monitorList.AddRange(render);
        MonitorCombo.ItemsSource = monitorList;

        MicCombo.ItemsSource = capture;

        if (_settings.FirstRun)
        {
            // Erste Einrichtung: VB-CABLE automatisch erkennen, Standard-Kopfhörer und -Mikrofon vorwählen.
            _settings.CableDeviceId = render.FirstOrDefault(d => d.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))?.Id;
            _settings.MonitorDeviceId = AudioEngine.GetDefaultDeviceId(DataFlow.Render, Role.Multimedia);
            _settings.MicDeviceId = AudioEngine.GetDefaultDeviceId(DataFlow.Capture, Role.Communications);
            _settings.FirstRun = false;
            if (_settings.CableDeviceId == null)
                SetStatus("Kein „CABLE Input“ gefunden. Installiere VB-CABLE (siehe README), damit Discord die Sounds hört. Bis dahin hörst nur du sie.");
        }

        CableCombo.SelectedItem = cableList.FirstOrDefault(d => d.Id == _settings.CableDeviceId) ?? Off;
        MonitorCombo.SelectedItem = monitorList.FirstOrDefault(d => d.Id == _settings.MonitorDeviceId) ?? Off;
        MicCombo.SelectedItem = capture.FirstOrDefault(d => d.Id == _settings.MicDeviceId) ?? capture.FirstOrDefault();
    }

    private void ApplyAudio()
    {
        if (_loading) return;

        var cable = CableCombo.SelectedItem as AudioDevice;
        var monitor = MonitorCombo.SelectedItem as AudioDevice;
        var mic = MicCombo.SelectedItem as AudioDevice;
        bool micOn = MicCheck.IsChecked == true;

        _settings.CableDeviceId = cable?.Id;
        _settings.MonitorDeviceId = monitor?.Id;
        _settings.MicDeviceId = mic?.Id;
        _settings.MicPassthrough = micOn;
        ScheduleSave();

        var warnings = new List<string>();
        if (micOn && mic != null && mic.Name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("„CABLE Output“ ist kein echtes Mikrofon (Rückkopplung). Bitte dein richtiges Mikrofon wählen.");
            micOn = false;
        }

        warnings.AddRange(_engine.Configure(cable?.Id, monitor?.Id, mic?.Id, micOn, (float)MicSlider.Value));
        if (warnings.Count > 0) SetStatus(string.Join("  ", warnings));
        else if (cable?.Id != null) SetStatus($"Bereit. Discord hört die Sounds über „{cable.Name}“.");
    }

    private void AudioSetting_Changed(object sender, RoutedEventArgs e) => ApplyAudio();

    private void MasterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _engine.MasterVolume = (float)e.NewValue;
        _settings.MasterVolume = e.NewValue;
        if (!_loading) ScheduleSave();
    }

    private void MicSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _engine.MicVolume = (float)e.NewValue;
        _settings.MicVolume = e.NewValue;
        if (!_loading) ScheduleSave();
    }

    // ---------- Sounds ----------

    private void AddItem(SoundItem item)
    {
        item.PropertyChanged += (_, _) => ScheduleSave();
        _sounds.Add(item);
        _engine.Preload(item.FilePath);
    }

    private void AddFiles(IEnumerable<string> files)
    {
        int added = 0;
        foreach (var file in files.Where(AudioFormats.IsSupported))
        {
            if (_sounds.Any(s => string.Equals(s.FilePath, file, StringComparison.OrdinalIgnoreCase))) continue;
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

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } item) Play(item);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        _sounds.Remove(item);
        _engine.Invalidate(item.FilePath);
        RegisterHotkeys();
        ScheduleSave();
    }

    private void StopAll_Click(object sender, RoutedEventArgs e) => _engine.StopAll();

    private void Play(SoundItem item)
    {
        try
        {
            _engine.Play(item.FilePath, (float)item.Volume);
        }
        catch (Exception ex)
        {
            SetStatus($"„{item.Name}“ konnte nicht abgespielt werden: {ex.Message}");
        }
    }

    // ---------- Hotkeys ----------

    private void SetHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        if (!CaptureHotkey(item.Name, out var hotkey)) return;

        if (hotkey != null)
        {
            foreach (var other in _sounds.Where(s => s != item && s.Hotkey == hotkey)) other.Hotkey = null;
            if (_settings.StopHotkey == hotkey) { _settings.StopHotkey = null; UpdateStopHotkeyButton(); }
        }
        item.Hotkey = hotkey;
        RegisterHotkeys();
        ScheduleSave();
    }

    private void StopHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (!CaptureHotkey("Alles stoppen", out var hotkey)) return;
        if (hotkey != null)
            foreach (var other in _sounds.Where(s => s.Hotkey == hotkey)) other.Hotkey = null;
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

        foreach (var item in _sounds.Where(s => s.Hotkey != null))
        {
            var current = item;
            if (!_hotkeys.Register(item.Hotkey!.Value, () => Play(current)))
                failed.Add($"{item.Hotkey} ({item.Name})");
        }
        if (_settings.StopHotkey is { } stop && !_hotkeys.Register(stop, _engine.StopAll))
            failed.Add($"{stop} (Stopp)");

        if (failed.Count > 0)
            SetStatus("Diese Hotkeys sind schon von einem anderen Programm belegt: " + string.Join(", ", failed));
    }

    private void UpdateStopHotkeyButton() =>
        StopHotkeyButton.Content = _settings.StopHotkey?.ToString() ?? "Hotkey festlegen…";

    // ---------- Hilfen ----------

    private static SoundItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as SoundItem;

    private void UpdateEmptyHint() =>
        EmptyHint.Visibility = _sounds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void SetStatus(string text) => StatusText.Text = text;

    private void ScheduleSave()
    {
        if (_loading) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        try
        {
            _settings.Sounds = _sounds.ToList();
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            SetStatus("Einstellungen konnten nicht gespeichert werden: " + ex.Message);
        }
    }
}
