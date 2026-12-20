using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Soundboard.Models;
using Soundboard.Themes;

namespace Soundboard.Online;

/// <summary>
/// Sucht auf YouTube (oder nimmt einen Link), spielt die Tonspur zum Vorhören nur lokal ab (Kopfhörer, nicht Discord)
/// und übergibt sie per Klick an das Soundboard. Die Arbeit macht yt-dlp, siehe <see cref="YtDlp"/>.
/// </summary>
public partial class YouTubeWindow : Window
{
    private const int PageSize = 20;
    private const int MaxResults = 100;
    /// <summary>Ab dieser Länge öffnet sich nach dem Hinzufügen gleich der Zuschneide-Editor.</summary>
    private const double TrimAfterSeconds = 15;

    private readonly ObservableCollection<YouTubeVideo> _results = new();
    private readonly AppSettings _settings;
    private readonly Func<string, string, bool, bool> _addSound;
    private readonly IProgress<string> _status;
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _searchCts;
    private string _query = "";
    private int _count;

    private IWavePlayer? _player;
    private WaveStream? _reader;
    private YouTubeVideo? _playing;

    /// <param name="addSound">(Name, Dateipfad, Zuschneiden öffnen) → true, wenn neu hinzugefügt.</param>
    public YouTubeWindow(Window owner, AppSettings settings, Func<string, string, bool, bool> addSound)
    {
        Owner = owner;
        _settings = settings;
        _addSound = addSound;
        _status = new Progress<string>(SetStatus);
        InitializeComponent();

        ResultList.ItemsSource = _results;
        SourceInitialized += (_, _) => Backdrop.Apply(this);
        Loaded += async (_, _) =>
        {
            SearchBox.Focus();
            // Schon beim Öffnen einrichten bzw. aktualisieren, damit die erste Suche schnell geht.
            try
            {
                await YtDlp.EnsureReadyAsync(_status, _closing.Token);
                if (_results.Count == 0 && _searchCts == null) SetStatus(DefaultStatus);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SetStatus(Message(ex)); }
        };
        if (!YtDlp.IsInstalled)
            ShowEmpty(true, "Wonach suchst du?", "Beim ersten Mal wird kurz das YouTube-Tool (yt-dlp) eingerichtet.");
    }

    private const string DefaultStatus = "Nur für den privaten Gebrauch. Achte auf Urheberrechte, wenn du Sounds weitergibst.";

    protected override void OnClosed(EventArgs e)
    {
        _closing.Cancel();
        _searchCts?.Cancel();
        StopPreview();
        base.OnClosed(e);
    }

    // ---------- Suche ----------

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchButton.Content = YtDlp.LooksLikeLink(SearchBox.Text) ? "Link laden" : "Suchen";
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        StartSearch();
    }

    private void Search_Click(object sender, RoutedEventArgs e) => StartSearch();

    private void More_Click(object sender, RoutedEventArgs e) => _ = SearchAsync(_query, Math.Min(_count + PageSize, MaxResults));

    private void StartSearch()
    {
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) { SearchBox.Focus(); return; }
        _ = SearchAsync(query, PageSize);
    }

    /// <summary>
    /// yt-dlp kennt keine Seiten, nur „die ersten N Treffer“. „Mehr laden“ fragt darum mehr ab
    /// und hängt nur die neuen an.
    /// </summary>
    private async Task SearchAsync(string query, int count)
    {
        _searchCts?.Cancel();
        var cts = _searchCts = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        bool isLink = YtDlp.LooksLikeLink(query);
        bool more = query == _query && count > _count && !isLink;
        SearchButton.IsEnabled = MoreButton.IsEnabled = false;

        try
        {
            await YtDlp.EnsureReadyAsync(_status, cts.Token);
            SetStatus(isLink ? "Lade Link …" : more ? "Lade weitere …" : $"Suche „{query}“ auf YouTube …");

            var results = isLink
                ? await YtDlp.ResolveLinkAsync(query, _status, cts.Token)
                : await YtDlp.SearchAsync(query, count, cts.Token);
            if (cts.IsCancellationRequested) return;

            if (!more)
            {
                StopPreview();
                _results.Clear();
                ResultScroller.ScrollToTop();
            }
            var known = _results.Select(r => r.Id).ToHashSet();
            foreach (var r in results.Where(r => known.Add(r.Id))) _results.Add(r);
            _query = query;
            _count = isLink ? 0 : count;

            MoreButton.Visibility = !isLink && results.Count >= count && count < MaxResults ? Visibility.Visible : Visibility.Collapsed;
            ShowEmpty(_results.Count == 0, "Nichts gefunden",
                isLink ? "Unter dem Link wurde kein Video gefunden." : "Versuch es mit einem anderen Begriff.");
            SetStatus(_results.Count == 0 ? "Keine Treffer."
                : isLink && _results.Count == 1 ? "▶ zum Reinhören, „Hinzufügen“ übernimmt den Sound."
                : $"{_results.Count} Videos. ▶ zum Reinhören, „Hinzufügen“ übernimmt den Sound.");
        }
        catch (OperationCanceledException)
        {
            // neue Suche gestartet oder Fenster geschlossen
        }
        catch (Exception ex)
        {
            SetStatus(Message(ex));
        }
        finally
        {
            if (_searchCts == cts) SearchButton.IsEnabled = MoreButton.IsEnabled = true;
        }
    }

    // ---------- Vorhören ----------

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } video) return;
        if (_playing == video) { StopPreview(); return; }
        if (video.TooLong) { SetStatus("Das Video ist zu lang (über 20 Minuten)."); return; }

        StopPreview();
        _playing = video;
        video.Playing = true;
        video.Busy = true;
        try
        {
            var path = await YtDlp.DownloadAudioAsync(video, _status, _closing.Token);
            video.Busy = false;
            if (_playing != video) return; // inzwischen anderes Video gewählt

            _reader = new MediaFoundationReader(path);
            _player = CreatePlayer();
            _player.Init(_reader);
            var player = _player;
            _player.PlaybackStopped += (_, _) => Dispatcher.InvokeAsync(() => { if (_player == player) StopPreview(); });
            _player.Play();
            SetStatus($"Spielt „{video.Title}“ (nur für dich).");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (_playing == video) StopPreview();
            SetStatus(ex is YouTubeException ? ex.Message : $"Reinhören nicht möglich: {ex.Message}");
        }
        finally
        {
            video.Busy = false;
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
        if (ItemOf(sender) is not { } video || video.Added || video.Busy || video.TooLong) return;
        video.Busy = true;
        try
        {
            var audio = await YtDlp.DownloadAudioAsync(video, _status, _closing.Token);
            Directory.CreateDirectory(SoundsFolder);
            var target = Path.Combine(SoundsFolder, $"{SafeFileName(video.Title)} ({video.Id}){Path.GetExtension(audio)}");
            if (!File.Exists(target)) File.Copy(audio, target);
            WriteSource(video);

            // Wie lang ist es wirklich? (Die Suche kennt die Länge nicht immer.)
            double seconds = video.Duration;
            try { using var r = new MediaFoundationReader(target); seconds = r.TotalTime.TotalSeconds; } catch { }

            video.Busy = false;
            video.Added = true;
            bool trim = seconds > TrimAfterSeconds;
            if (trim) StopPreview();
            bool isNew = _addSound(video.Title, target, trim);
            SetStatus(isNew ? $"„{video.Title}“ hinzugefügt. Den Hotkey legst du im Hauptfenster fest."
                            : $"„{video.Title}“ ist schon im Soundboard.");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            SetStatus(ex is YouTubeException ? ex.Message : $"Hinzufügen fehlgeschlagen: {ex.Message}");
        }
        finally
        {
            video.Busy = false;
        }
    }

    /// <summary>Hier landen übernommene Sounds dauerhaft (neben settings.json).</summary>
    private static string SoundsFolder =>
        Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "YouTube-Sounds");

    /// <summary>Herkunft mitschreiben, damit man später weiß, woher ein Sound stammt.</summary>
    private static void WriteSource(YouTubeVideo video)
    {
        try
        {
            var line = $"{video.Title}  |  {video.Channel}  |  {video.Url}";
            var file = Path.Combine(SoundsFolder, "Quellen.txt");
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
        var clean = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim().TrimEnd('.');
        if (clean.Length > 60) clean = clean[..60].Trim();
        return clean.Length == 0 ? "Sound" : clean;
    }

    // ---------- Hilfen ----------

    private void OpenPage_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } video) OpenUrl(video.Url);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static string Message(Exception ex) => ex is YouTubeException ? ex.Message : "Fehler: " + ex.Message;

    private static YouTubeVideo? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as YouTubeVideo;

    private void ShowEmpty(bool show, string title, string text)
    {
        EmptyHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = title;
        EmptyText.Text = text;
    }

    private void SetStatus(string text) => StatusText.Text = text;
}
