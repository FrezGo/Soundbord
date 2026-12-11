using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Soundboard.Audio;
using Soundboard.Models;
using Soundboard.Themes;

namespace Soundboard.Online;

/// <summary>
/// Sucht Sounds auf Freesound.org, spielt sie zum Vorhören nur lokal ab (Kopfhörer, nicht Discord)
/// und übergibt sie per Klick an das Soundboard.
/// </summary>
public partial class OnlineSearchWindow : Window
{
    private readonly ObservableCollection<OnlineSound> _results = new();
    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly Func<string, string, bool> _addSound;
    private CancellationTokenSource? _searchCts;
    private string _query = "";
    private int _page = 1;
    private int _total;

    private IWavePlayer? _player;
    private WaveStream? _reader;
    private OnlineSound? _playing;

    /// <param name="addSound">(Name, Dateipfad) → true, wenn neu hinzugefügt.</param>
    public OnlineSearchWindow(Window owner, AppSettings settings, Action save, Func<string, string, bool> addSound)
    {
        Owner = owner;
        _settings = settings;
        _save = save;
        _addSound = addSound;
        InitializeComponent();

        ResultList.ItemsSource = _results;
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        Loaded += (_, _) => (HasKey ? SearchBox : KeyBox).Focus();
        UpdateKeyUi();
    }

    protected override void OnClosed(EventArgs e)
    {
        _searchCts?.Cancel();
        StopPreview();
        base.OnClosed(e);
    }

    private bool HasKey => !string.IsNullOrWhiteSpace(_settings.FreesoundApiKey);

    // ---------- API-Schlüssel ----------

    private void UpdateKeyUi(bool forceShow = false)
    {
        bool showKey = forceShow || !HasKey;
        KeyPanel.Visibility = showKey ? Visibility.Visible : Visibility.Collapsed;
        SearchPanel.IsEnabled = HasKey;
        ChangeKeyButton.Visibility = HasKey && !showKey ? Visibility.Visible : Visibility.Collapsed;
        if (showKey) KeyBox.Text = _settings.FreesoundApiKey ?? "";
    }

    private void GetKey_Click(object sender, RoutedEventArgs e) => OpenUrl(FreesoundClient.ApplyUrl);

    private void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Text.Trim();
        if (key.Length < 20 || key.Contains(' '))
        {
            SetStatus("Das sieht nicht wie ein Freesound-Schlüssel aus (eine lange Zeichenfolge ohne Leerzeichen).");
            return;
        }
        _settings.FreesoundApiKey = key;
        _save();
        UpdateKeyUi();
        SetStatus("Schlüssel gespeichert. Jetzt kannst du suchen.");
        SearchBox.Focus();
        if (_query.Length > 0) _ = SearchAsync(_query, 1);
    }

    private void ChangeKey_Click(object sender, RoutedEventArgs e)
    {
        UpdateKeyUi(forceShow: true);
        KeyBox.Focus();
        KeyBox.SelectAll();
    }

    // ---------- Suche ----------

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        StartSearch();
    }

    private void Search_Click(object sender, RoutedEventArgs e) => StartSearch();

    private void More_Click(object sender, RoutedEventArgs e) => _ = SearchAsync(_query, _page + 1);

    private void StartSearch()
    {
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) { SearchBox.Focus(); return; }
        _ = SearchAsync(query, 1);
    }

    private async Task SearchAsync(string query, int page)
    {
        if (!HasKey) { UpdateKeyUi(); return; }

        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        SearchButton.IsEnabled = MoreButton.IsEnabled = false;
        SetStatus(page == 1 ? $"Suche „{query}“ …" : "Lade weitere …");

        try
        {
            var (results, total) = await FreesoundClient.SearchAsync(query, _settings.FreesoundApiKey!, page, cts.Token);
            if (cts.IsCancellationRequested) return;

            if (page == 1)
            {
                StopPreview();
                _results.Clear();
                ResultScroller.ScrollToTop();
                _total = total;
            }
            foreach (var r in results) _results.Add(r);
            _query = query;
            _page = page;

            MoreButton.Visibility = _results.Count < _total && results.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowEmpty(_results.Count == 0, "Nichts gefunden", "Versuch es mit einem anderen oder englischen Begriff.");
            SetStatus(_total == 0 ? "Keine Treffer." : $"{_total:N0} Treffer. ▶ zum Vorhören, „Hinzufügen“ übernimmt den Sound.");
        }
        catch (FreesoundException ex)
        {
            SetStatus(ex.Message);
            if (ex.Message.Contains("Schlüssel")) UpdateKeyUi(forceShow: true);
        }
        catch (OperationCanceledException)
        {
            // neue Suche gestartet oder Fenster geschlossen
        }
        catch (Exception ex)
        {
            SetStatus("Suche fehlgeschlagen: " + ex.Message);
        }
        finally
        {
            if (_searchCts == cts) SearchButton.IsEnabled = MoreButton.IsEnabled = true;
        }
    }

    // ---------- Vorhören ----------

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } sound) return;
        if (_playing == sound) { StopPreview(); return; }

        StopPreview();
        _playing = sound;
        sound.Playing = true;
        try
        {
            var path = await FreesoundClient.DownloadPreviewAsync(sound);
            if (_playing != sound) return; // inzwischen anderer Sound gewählt

            _reader = AudioFormats.OpenReader(path);
            _player = CreatePlayer();
            _player.Init(_reader);
            var player = _player;
            _player.PlaybackStopped += (_, _) => Dispatcher.InvokeAsync(() => { if (_player == player) StopPreview(); });
            _player.Play();
        }
        catch (Exception ex)
        {
            StopPreview();
            SetStatus(ex is FreesoundException ? ex.Message : $"Vorhören nicht möglich: {ex.Message}");
        }
    }

    /// <summary>Vorschau läuft nur auf dem Mithör-Gerät (Kopfhörer), Discord hört sie nicht.</summary>
    private IWavePlayer CreatePlayer()
    {
        if (_settings.MonitorDeviceId is { } id)
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                return new WasapiOut(enumerator.GetDevice(id), AudioClientShareMode.Shared, true, 100);
            }
            catch
            {
                // Gerät nicht mehr da: Standardgerät nehmen
            }
        }
        return new WasapiOut(AudioClientShareMode.Shared, 100);
    }

    private void StopPreview()
    {
        if (_playing != null) _playing.Playing = false;
        _playing = null;
        var player = _player;
        _player = null;
        try { player?.Stop(); } catch { }
        player?.Dispose();
        _reader?.Dispose();
        _reader = null;
    }

    // ---------- Hinzufügen ----------

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } sound || sound.Added || sound.Busy) return;
        sound.Busy = true;
        try
        {
            var preview = await FreesoundClient.DownloadPreviewAsync(sound);
            var target = Path.Combine(SoundsFolder, $"{SafeFileName(sound.CleanName)} (freesound {sound.Id}).mp3");
            Directory.CreateDirectory(SoundsFolder);
            if (!File.Exists(target)) File.Copy(preview, target);
            WriteCredit(sound);

            bool isNew = _addSound(sound.CleanName, target);
            sound.Added = true;
            SetStatus(isNew ? $"„{sound.CleanName}“ hinzugefügt. Den Hotkey legst du im Hauptfenster fest."
                            : $"„{sound.CleanName}“ ist schon im Soundboard.");
        }
        catch (Exception ex)
        {
            SetStatus(ex is FreesoundException ? ex.Message : $"Hinzufügen fehlgeschlagen: {ex.Message}");
        }
        finally
        {
            sound.Busy = false;
        }
    }

    /// <summary>Hier landen heruntergeladene Sounds dauerhaft (neben settings.json).</summary>
    private static string SoundsFolder =>
        Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "Online-Sounds");

    /// <summary>Quelle und Lizenz mitschreiben, damit man bei CC BY die Urheber nennen kann.</summary>
    private static void WriteCredit(OnlineSound sound)
    {
        try
        {
            var line = $"{sound.CleanName}  |  von {sound.Author}  |  {sound.License} ({sound.LicenseUrl})  |  {sound.PageUrl}";
            var file = Path.Combine(SoundsFolder, "Quellen und Lizenzen.txt");
            if (File.Exists(file) && File.ReadLines(file).Contains(line)) return;
            File.AppendAllLines(file, new[] { line });
        }
        catch
        {
            // nur Komfort, kein Grund zum Abbrechen
        }
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (clean.Length > 60) clean = clean[..60].Trim();
        return clean.Length == 0 ? "Sound" : clean;
    }

    // ---------- Hilfen ----------

    private void OpenPage_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } sound) OpenUrl(sound.PageUrl);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static OnlineSound? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as OnlineSound;

    private void ShowEmpty(bool show, string title, string text)
    {
        EmptyHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = title;
        EmptyText.Text = text;
    }

    private void SetStatus(string text) => StatusText.Text = text;
}
