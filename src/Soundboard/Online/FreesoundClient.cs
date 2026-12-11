using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Soundboard.Online;

/// <summary>Ein Suchergebnis von Freesound.org.</summary>
public sealed class OnlineSound : INotifyPropertyChanged
{
    private bool _added;
    private bool _busy;
    private bool _playing;

    public long Id { get; init; }
    public string Name { get; init; } = "";
    public string Author { get; init; } = "";
    public string LicenseUrl { get; init; } = "";
    public double Duration { get; init; }
    public string PreviewUrl { get; init; } = "";

    public string PageUrl => $"https://freesound.org/s/{Id}/";

    public string License => LicenseUrl switch
    {
        var l when l.Contains("zero", StringComparison.OrdinalIgnoreCase) => "CC0",
        var l when l.Contains("sampling", StringComparison.OrdinalIgnoreCase) => "Sampling+",
        var l when l.Contains("by-nc", StringComparison.OrdinalIgnoreCase) => "CC BY-NC",
        var l when l.Contains("/by/", StringComparison.OrdinalIgnoreCase) => "CC BY",
        _ => "CC",
    };

    public string Info =>
        $"{(Duration < 60 ? $"{Duration:0.0} s" : TimeSpan.FromSeconds(Duration).ToString(@"m\:ss"))}  ·  {Author}  ·  {License}";

    /// <summary>Anzeigename ohne Dateiendung (viele Uploads heißen "xyz.wav").</summary>
    public string CleanName
    {
        get
        {
            var ext = Path.GetExtension(Name);
            return ext.Length is > 1 and <= 5 ? Path.GetFileNameWithoutExtension(Name) : Name;
        }
    }

    public bool Added { get => _added; set { if (Set(ref _added, value)) OnPropertyChanged(nameof(AddText)); } }
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) OnPropertyChanged(nameof(AddText)); } }
    public bool Playing { get => _playing; set { if (Set(ref _playing, value)) OnPropertyChanged(nameof(PlayText)); } }

    public string AddText => Added ? "✓  Hinzugefügt" : Busy ? "Lädt …" : "+  Hinzufügen";
    public string PlayText => Playing ? "■" : "▶";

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

public sealed class FreesoundException(string message) : Exception(message);

/// <summary>
/// Sehr kleiner Client für die Freesound-API v2 (https://freesound.org/docs/api/).
/// Suche braucht einen kostenlosen API-Schlüssel ("Token"). Die Vorschau-MP3s (ca. 128 kbit/s) sind ohne
/// Anmeldung abrufbar; die Originaldateien bräuchten OAuth2, darum nutzen wir die Vorschau als Sound.
/// </summary>
public static class FreesoundClient
{
    public const string ApplyUrl = "https://freesound.org/apiv2/apply/";
    public const int PageSize = 30;

    /// <summary>Soundboard-Sounds sind kurz. Längere Aufnahmen (Musik, Atmo) filtern wir raus.</summary>
    private const string Filter = "duration:[0 TO 30]";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { BaseAddress = new Uri("https://freesound.org/apiv2/"), Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Soundboard/0.3 (+https://github.com/FrezGo/Soundbord)");
        return http;
    }

    public static async Task<(List<OnlineSound> Results, int Total)> SearchAsync(string query, string apiKey, int page, CancellationToken ct)
    {
        var url = "search/?query=" + Uri.EscapeDataString(query)
                  + "&filter=" + Uri.EscapeDataString(Filter)
                  + "&fields=id,name,username,license,duration,previews"
                  + $"&page_size={PageSize}&page={page}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", apiKey.Trim());

        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, ct);
        }
        catch (HttpRequestException)
        {
            throw new FreesoundException("Keine Verbindung zu Freesound. Bist du online?");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new FreesoundException("Freesound antwortet gerade nicht. Versuch es gleich noch einmal.");
        }

        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized:
                case HttpStatusCode.Forbidden:
                    throw new FreesoundException("Der API-Schlüssel wurde abgelehnt. Prüfe ihn unter „Schlüssel ändern“.");
                case HttpStatusCode.NotFound when page > 1:
                    return (new List<OnlineSound>(), 0); // keine weiteren Seiten
                case HttpStatusCode.TooManyRequests:
                    throw new FreesoundException("Zu viele Suchen in kurzer Zeit. Warte eine Minute.");
            }
            if (!response.IsSuccessStatusCode)
                throw new FreesoundException($"Freesound meldet einen Fehler ({(int)response.StatusCode}).");

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;
            int total = root.TryGetProperty("count", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0;

            var results = new List<OnlineSound>();
            if (root.TryGetProperty("results", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    string? preview = null;
                    if (item.TryGetProperty("previews", out var previews))
                        preview = Str(previews, "preview-hq-mp3") ?? Str(previews, "preview-lq-mp3");
                    if (preview == null) continue;

                    results.Add(new OnlineSound
                    {
                        Id = item.TryGetProperty("id", out var id) ? id.GetInt64() : 0,
                        Name = Str(item, "name") ?? "Sound",
                        Author = Str(item, "username") ?? "",
                        LicenseUrl = Str(item, "license") ?? "",
                        Duration = item.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0,
                        PreviewUrl = preview,
                    });
                }
            }
            return (results, total);
        }
    }

    /// <summary>Lädt die Vorschau-MP3 in einen Zwischenordner (nur einmal pro Sound).</summary>
    public static async Task<string> DownloadPreviewAsync(OnlineSound sound, CancellationToken ct = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), "Soundboard", "freesound");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{sound.Id}.mp3");
        if (File.Exists(path) && new FileInfo(path).Length > 0) return path;

        try
        {
            var tmp = path + ".part";
            await using (var source = await Http.GetStreamAsync(sound.PreviewUrl, ct))
            await using (var target = File.Create(tmp))
                await source.CopyToAsync(target, ct);
            File.Move(tmp, path, true);
            return path;
        }
        catch (HttpRequestException)
        {
            throw new FreesoundException($"„{sound.CleanName}“ konnte nicht geladen werden.");
        }
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
