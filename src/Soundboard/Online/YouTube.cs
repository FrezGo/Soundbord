using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Soundboard.Online;

/// <summary>Ein Video aus der YouTube-Suche oder von einem eingefügten Link.</summary>
public sealed class YouTubeVideo : INotifyPropertyChanged
{
    private bool _added;
    private bool _busy;
    private bool _playing;

    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Channel { get; init; } = "";
    /// <summary>Länge in Sekunden, 0 = unbekannt (z. B. Livestream).</summary>
    public double Duration { get; init; }

    public string Url => $"https://www.youtube.com/watch?v={Id}";
    public string Thumbnail => $"https://i.ytimg.com/vi/{Id}/mqdefault.jpg";

    public string DurationText => Duration <= 0 ? "" :
        Duration < 3600 ? TimeSpan.FromSeconds(Duration).ToString(@"m\:ss") : TimeSpan.FromSeconds(Duration).ToString(@"h\:mm\:ss");

    public string Info => string.Join("  ·  ", new[] { DurationText, Channel }.Where(s => s.Length > 0));

    /// <summary>Lange Videos brauchen ewig zum Laden und sind als Sound unbrauchbar.</summary>
    public bool TooLong => Duration > YtDlp.MaxDurationSeconds;

    public bool Added { get => _added; set { if (Set(ref _added, value)) OnPropertyChanged(nameof(AddText)); } }
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) { OnPropertyChanged(nameof(AddText)); OnPropertyChanged(nameof(PlayText)); } } }
    public bool Playing { get => _playing; set { if (Set(ref _playing, value)) OnPropertyChanged(nameof(PlayText)); } }

    public string AddText => Added ? "✓  Hinzugefügt" : Busy ? "Lädt …" : TooLong ? "Zu lang" : "+  Hinzufügen";
    public string PlayText => Playing ? (Busy ? "…" : "■") : "▶";

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class YouTubeException(string message) : Exception(message);

/// <summary>
/// Steuert yt-dlp (https://github.com/yt-dlp/yt-dlp) als eigenen Prozess.
/// yt-dlp.exe wird beim ersten Gebrauch nach %LocalAppData%\Soundboard\tools geladen und höchstens einmal am Tag
/// aktualisiert, weil YouTube öfter etwas ändert. Für Downloads braucht yt-dlp inzwischen eine JavaScript-Laufzeit
/// (Deno); die wird ebenfalls einmalig geladen, wenn sie nicht schon installiert ist.
/// Ohne ffmpeg: wir laden die fertige M4A-Tonspur (AAC), die Windows selbst abspielen kann.
/// </summary>
public static class YtDlp
{
    public const int MaxDurationSeconds = 20 * 60;

    private const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    private const string DenoUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

    /// <summary>M4A bevorzugt (Windows kann AAC), sonst irgendeine AAC-Spur, zur Not das kleine MP4 (Format 18).</summary>
    private const string AudioFormat = "bestaudio[ext=m4a]/bestaudio[acodec^=mp4a]/18";

    private static readonly SemaphoreSlim SetupLock = new(1, 1);
    private static readonly HttpClient Http = CreateHttp();
    private static bool _updateChecked;
    private static string? _deno;

    public static string ToolsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soundboard", "tools");

    private static string ExePath => Path.Combine(ToolsFolder, "yt-dlp.exe");
    private static string LocalDeno => Path.Combine(ToolsFolder, "deno.exe");
    private static string UpdateStamp => Path.Combine(ToolsFolder, "yt-dlp.updated");

    public static string CacheFolder => Path.Combine(Path.GetTempPath(), "Soundboard", "youtube");

    public static bool IsInstalled => File.Exists(ExePath);

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Soundboard (+https://github.com/FrezGo/Soundbord)");
        return http;
    }

    // ---------- Einrichtung und Updates ----------

    /// <summary>Lädt yt-dlp beim ersten Mal und prüft einmal am Tag auf ein Update.</summary>
    public static async Task EnsureReadyAsync(IProgress<string> status, CancellationToken ct)
    {
        await SetupLock.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(ToolsFolder);
            if (!File.Exists(ExePath))
            {
                status.Report("YouTube-Tool wird einmalig eingerichtet (yt-dlp, ca. 18 MB) …");
                await DownloadFileAsync(YtDlpUrl, ExePath, ct);
                TouchStamp();
                _updateChecked = true;
                return;
            }

            if (_updateChecked) return;
            _updateChecked = true;
            var last = File.Exists(UpdateStamp) ? File.GetLastWriteTimeUtc(UpdateStamp) : DateTime.MinValue;
            if (DateTime.UtcNow - last < TimeSpan.FromHours(20)) return;

            status.Report("Prüfe, ob es ein YouTube-Update gibt …");
            try
            {
                // yt-dlp aktualisiert sich selbst (ersetzt die exe). Fehler sind kein Grund abzubrechen.
                await RunAsync(new[] { "-U" }, ct, TimeSpan.FromMinutes(2));
                TouchStamp();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { }
        }
        finally
        {
            SetupLock.Release();
        }
    }

    /// <summary>Erzwingt beim nächsten Gebrauch eine Update-Prüfung (nach einem Fehler sinnvoll).</summary>
    public static void RequestUpdateCheck()
    {
        _updateChecked = false;
        try { if (File.Exists(UpdateStamp)) File.Delete(UpdateStamp); } catch { }
    }

    private static void TouchStamp()
    {
        try { File.WriteAllText(UpdateStamp, DateTime.UtcNow.ToString("O")); } catch { }
    }

    /// <summary>Deno auf dem PATH oder in unserem tools-Ordner; sonst einmalig laden (ca. 45 MB).</summary>
    private static async Task<string> EnsureDenoAsync(IProgress<string> status, CancellationToken ct)
    {
        if (_deno != null && File.Exists(_deno)) return _deno;
        await SetupLock.WaitAsync(ct);
        try
        {
            var found = FindOnPath("deno.exe") ?? (File.Exists(LocalDeno) ? LocalDeno : null);
            if (found == null)
            {
                status.Report("Einmalig: Deno wird geladen (braucht YouTube zum Herunterladen, ca. 45 MB) …");
                Directory.CreateDirectory(ToolsFolder);
                var zip = Path.Combine(ToolsFolder, "deno.zip");
                await DownloadFileAsync(DenoUrl, zip, ct);
                try
                {
                    using var archive = ZipFile.OpenRead(zip);
                    var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals("deno.exe", StringComparison.OrdinalIgnoreCase))
                                ?? throw new YouTubeException("Deno konnte nicht entpackt werden.");
                    entry.ExtractToFile(LocalDeno, overwrite: true);
                }
                finally
                {
                    try { File.Delete(zip); } catch { }
                }
                found = LocalDeno;
            }
            return _deno = found;
        }
        finally
        {
            SetupLock.Release();
        }
    }

    private static string? FindOnPath(string exe)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim().Trim('"'), exe);
                if (dir.Length > 0 && File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    private static async Task DownloadFileAsync(string url, string target, CancellationToken ct)
    {
        var tmp = target + ".part";
        try
        {
            await using (var source = await Http.GetStreamAsync(url, ct))
            await using (var file = File.Create(tmp))
                await source.CopyToAsync(file, ct);
            File.Move(tmp, target, true);
        }
        catch (HttpRequestException)
        {
            throw new YouTubeException("Download fehlgeschlagen. Bist du online?");
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    // ---------- Suche und Links ----------

    /// <summary>Erkennt YouTube-Links (watch, youtu.be, shorts, music, embed, live).</summary>
    public static bool LooksLikeLink(string text) =>
        Regex.IsMatch(text.Trim(), @"^(https?://)?([\w-]+\.)?(youtube\.com|youtu\.be|youtube-nocookie\.com)/", RegexOptions.IgnoreCase);

    public static async Task<List<YouTubeVideo>> SearchAsync(string query, int count, CancellationToken ct)
    {
        // Flache Suche: nur Titel/Länge/Kanal, schnell und ohne JavaScript-Laufzeit.
        var json = await RunAsync(new[] { "--flat-playlist", "-J", "--no-warnings", $"ytsearch{count}:{query}" }, ct, TimeSpan.FromSeconds(60));
        return Parse(json);
    }

    /// <summary>Infos zu einem eingefügten Link. Playlists werden flach aufgelistet.</summary>
    public static async Task<List<YouTubeVideo>> ResolveLinkAsync(string url, IProgress<string> status, CancellationToken ct)
    {
        var id = VideoIdFromLink(url);
        var args = new List<string> { "--flat-playlist", "-J", "--no-warnings" };
        if (id != null)
        {
            // Einzelnes Video: nur die Metadaten, ohne Formate (kein Deno nötig).
            args.AddRange(new[] { "--no-playlist", "--ignore-no-formats-error", "--extractor-args", "youtube:player_skip=js" });
        }
        args.Add(url.Trim());
        try
        {
            return Parse(await RunAsync(args, ct, TimeSpan.FromSeconds(60)));
        }
        catch (YouTubeException) when (id != null)
        {
            // Zweiter Versuch mit voller Abfrage (inkl. Deno), falls YouTube die schnelle Variante ablehnt.
            var deno = await EnsureDenoAsync(status, ct);
            return Parse(await RunAsync(new[] { "-J", "--no-warnings", "--no-playlist", "--ignore-no-formats-error", "--js-runtimes", $"deno:{deno}", url.Trim() },
                ct, TimeSpan.FromSeconds(90)));
        }
    }

    public static string? VideoIdFromLink(string url)
    {
        var m = Regex.Match(url, @"(?:[?&]v=|youtu\.be/|/shorts/|/embed/|/live/|/v/)([A-Za-z0-9_-]{11})");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static List<YouTubeVideo> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var list = new List<YouTubeVideo>();
        if (root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in entries.EnumerateArray())
                if (ToVideo(e) is { } v) list.Add(v);
        }
        else if (ToVideo(root) is { } single)
        {
            list.Add(single);
        }
        return list;
    }

    private static YouTubeVideo? ToVideo(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var id = Str(e, "id");
        if (id is not { Length: 11 }) return null; // Kanäle/Playlists in den Ergebnissen überspringen
        return new YouTubeVideo
        {
            Id = id,
            Title = Str(e, "title") ?? "YouTube-Video",
            Channel = Str(e, "channel") ?? Str(e, "uploader") ?? "",
            Duration = e.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0,
        };
    }

    // ---------- Herunterladen ----------

    /// <summary>Lädt die Tonspur in den Zwischenordner (nur einmal pro Video) und gibt den Pfad zurück.</summary>
    public static async Task<string> DownloadAudioAsync(YouTubeVideo video, IProgress<string> status, CancellationToken ct)
    {
        Directory.CreateDirectory(CacheFolder);
        var cached = Directory.EnumerateFiles(CacheFolder, video.Id + ".*")
            .FirstOrDefault(f => !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".ytdl", StringComparison.OrdinalIgnoreCase)
                                 && new FileInfo(f).Length > 0);
        if (cached != null) return cached;

        var deno = await EnsureDenoAsync(status, ct);
        status.Report($"Lade „{video.Title}“ …");
        var output = await RunAsync(new[]
        {
            "--no-playlist", "--no-warnings", "--no-progress",
            "-f", AudioFormat,
            "--js-runtimes", $"deno:{deno}",
            "-o", Path.Combine(CacheFolder, "%(id)s.%(ext)s"),
            "--print", "after_move:filepath",
            video.Url,
        }, ct, TimeSpan.FromMinutes(10));

        var path = output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && File.Exists(l));
        return path ?? throw new YouTubeException($"„{video.Title}“ konnte nicht geladen werden.");
    }

    // ---------- Prozess ----------

    private static async Task<string> RunAsync(IEnumerable<string> args, CancellationToken ct, TimeSpan timeout)
    {
        if (!File.Exists(ExePath)) throw new YouTubeException("Das YouTube-Tool fehlt. Versuch es noch einmal.");

        var psi = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = ToolsFolder,
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        psi.ArgumentList.Add("--encoding");
        psi.ArgumentList.Add("utf-8");
        psi.ArgumentList.Add("--ignore-config");
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new YouTubeException("yt-dlp ließ sich nicht starten: " + ex.Message +
                                       " (Virenscanner? Notfalls den Ordner %LocalAppData%\\Soundboard\\tools freigeben.)");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        var stdout = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            if (ct.IsCancellationRequested) throw;
            throw new YouTubeException("YouTube antwortet nicht. Versuch es gleich noch einmal.");
        }

        var output = await stdout;
        var error = await stderr;
        if (process.ExitCode != 0) throw new YouTubeException(Explain(error));
        return output;
    }

    /// <summary>Übersetzt die häufigsten yt-dlp-Fehler in verständliche Sätze.</summary>
    private static string Explain(string stderr)
    {
        var line = stderr.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR", StringComparison.Ordinal)) ?? stderr.Trim();
        bool Has(string s) => line.Contains(s, StringComparison.OrdinalIgnoreCase);

        if (Has("Sign in to confirm") && Has("bot"))
            return "YouTube hält dich gerade für einen Bot. Warte ein paar Minuten oder öffne YouTube einmal im Browser.";
        if (Has("age") && (Has("Sign in") || Has("confirm your age")))
            return "Das Video hat eine Altersbeschränkung und lässt sich ohne Anmeldung nicht laden.";
        if (Has("Private video")) return "Das Video ist privat.";
        if (Has("Video unavailable") || Has("not available")) return "Das Video ist nicht verfügbar (gelöscht oder in deinem Land gesperrt).";
        if (Has("live event") || Has("is live")) return "Livestreams lassen sich nicht importieren.";
        if (Has("Requested format is not available")) return "Für dieses Video gibt es keine passende Tonspur.";
        if (Has("Unable to download") || Has("getaddrinfo") || Has("timed out") || Has("Connection"))
            return "Keine Verbindung zu YouTube. Bist du online?";

        RequestUpdateCheck(); // vielleicht hat YouTube etwas geändert
        var text = line.StartsWith("ERROR:", StringComparison.Ordinal) ? line[6..].Trim() : line;
        if (text.Length > 220) text = text[..220] + " …";
        return text.Length == 0 ? "YouTube-Fehler. Versuch es noch einmal." : "YouTube-Fehler: " + text;
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
