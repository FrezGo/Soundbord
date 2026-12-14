using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace Soundboard.Remote;

/// <summary>Ein Sound, wie ihn die Handy-Seite sieht. Image: Kennung des Bildes (ändert sich mit dem Bild), null = keins.</summary>
public sealed record RemoteSound(string Id, string Name, string? Hotkey, string? Image, bool Playing);

/// <summary>
/// Kleiner Webserver im lokalen Netz, über den ein Handy Sounds auslösen kann.
/// Bewusst ohne HttpListener: der bräuchte für Zugriffe von außerhalb des PCs Admin-Rechte (URL-ACL).
/// Schutz: nur Geräte aus privaten Netzen (WLAN/LAN), jede API-Anfrage braucht den Zugangscode,
/// und nach zu vielen falschen Codes wird die Adresse für einige Minuten gesperrt.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    public const int DefaultPort = 8765;
    private const int MaxFailures = 10;
    private static readonly TimeSpan BlockTime = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly byte[] Page = LoadPage();

    private readonly Dispatcher _ui;
    private readonly Func<IReadOnlyList<RemoteSound>> _list;
    private readonly Action<string> _play;
    private readonly Action _stop;
    private readonly Func<string, byte[]?> _image;
    private readonly ConcurrentDictionary<IPAddress, (int Count, DateTime Until)> _failures = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    public RemoteServer(Dispatcher ui, Func<IReadOnlyList<RemoteSound>> list, Action<string> play, Action stop, Func<string, byte[]?> image)
    {
        _ui = ui;
        _list = list;
        _play = play;
        _stop = stop;
        _image = image;
    }

    public string Token { get; set; } = NewToken();
    public int Port { get; private set; }
    public bool IsRunning => _listener != null;

    /// <summary>Startet den Server. Wirft SocketException, wenn der Port belegt ist.</summary>
    public void Start(int port)
    {
        Stop();
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        _listener = listener;
        _cts = new CancellationTokenSource();
        Port = port;
        _ = AcceptLoop(listener, _cts.Token);
    }

    /// <summary>Wie Start, liefert aber statt einer Exception eine verständliche Fehlermeldung (null = läuft).</summary>
    public string? TryStart(int port)
    {
        try
        {
            Start(port);
            return null;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            return $"Port {port} wird schon von einem anderen Programm benutzt.";
        }
        catch (Exception ex)
        {
            return "Fernbedienung konnte nicht gestartet werden: " + ex.Message;
        }
    }

    public void Stop()
    {
        _cts?.Cancel();
        _listener?.Stop();
        _listener = null;
        _cts = null;
    }

    public void Dispose() => Stop();

    /// <summary>Zufälliger Zugangscode ohne leicht verwechselbare Zeichen (0/o, 1/l/i).</summary>
    public static string NewToken()
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
        return string.Create(10, 0, (span, _) =>
        {
            for (int i = 0; i < span.Length; i++) span[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        });
    }

    /// <summary>Stabile ID für einen Sound, damit das Handy auch nach Umsortieren den richtigen trifft.</summary>
    public static string IdFor(string filePath) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(filePath.ToLowerInvariant())))[..12].ToLowerInvariant();

    /// <summary>IPv4-Adressen dieses PCs im lokalen Netz, die mit Router (also echtes WLAN/LAN) zuerst.</summary>
    public static List<IPAddress> GetLocalAddresses()
    {
        var result = new List<(IPAddress Ip, bool HasGateway)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = nic.GetIPProperties();
                bool gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                                                               && !g.Address.Equals(IPAddress.Any));
                foreach (var addr in props.UnicastAddresses)
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(addr.Address))
                        result.Add((addr.Address, gateway));
            }
        }
        catch (NetworkInformationException) { }
        return result.OrderByDescending(r => r.HasGateway).Select(r => r.Ip).Distinct().ToList();
    }

    private static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127); // CGNAT, z.B. Handy-Hotspot
    }

    private static byte[] LoadPage()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Soundboard.Remote.remote.html");
        if (stream == null) return Encoding.UTF8.GetBytes("remote.html fehlt");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    // ---------- Verbindungen ----------

    private async Task AcceptLoop(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch { return; } // Stop() wurde aufgerufen
            _ = Handle(client);
        }
    }

    private async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                if (remote == null || !IsPrivate(remote)) return; // nur lokales Netz

                using var stream = client.GetStream();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var request = await ReadRequest(stream, timeout.Token);
                if (request == null) return;

                var (status, type, body) = Route(request.Value, remote);
                await Respond(stream, status, type, body, timeout.Token);
            }
            catch
            {
                // Abgebrochene oder kaputte Verbindungen ignorieren.
            }
        }
    }

    private readonly record struct Request(string Method, string Path, Dictionary<string, string> Query, Dictionary<string, string> Headers);

    private static async Task<Request?> ReadRequest(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        int length = 0;
        while (true)
        {
            if (length == buffer.Length) return null; // Kopf zu groß
            int read = await stream.ReadAsync(buffer.AsMemory(length), ct);
            if (read == 0) return null;
            length += read;
            if (buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8) >= 0) break;
        }

        var lines = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length < 2) return null;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        var target = first[1];
        int q = target.IndexOf('?');
        var path = q >= 0 ? target[..q] : target;
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (q >= 0)
            foreach (var pair in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) query[Uri.UnescapeDataString(pair[..eq])] = Uri.UnescapeDataString(pair[(eq + 1)..]);
            }

        return new Request(first[0].ToUpperInvariant(), path, query, headers);
    }

    private (int Status, string Type, byte[] Body) Route(Request req, IPAddress remote)
    {
        if (req.Method == "GET" && (req.Path == "/" || req.Path == "/index.html"))
            return (200, "text/html; charset=utf-8", Page);

        if (!req.Path.StartsWith("/api/", StringComparison.Ordinal))
            return (404, "text/plain", "Nicht gefunden"u8.ToArray());

        if (!Authorized(req, remote))
            return (401, "text/plain", "Falscher Code"u8.ToArray());

        switch (req.Method, req.Path)
        {
            case ("GET", "/api/sounds"):
                var sounds = _ui.Invoke(_list);
                return (200, "application/json", JsonSerializer.SerializeToUtf8Bytes(sounds, Json));

            case ("GET", "/api/image"):
                if (!req.Query.TryGetValue("id", out var imageId)) return (400, "text/plain", Array.Empty<byte>());
                var jpeg = _ui.Invoke(() => _image(imageId));
                return jpeg == null ? (404, "text/plain", Array.Empty<byte>()) : (200, "image/jpeg", jpeg);

            case ("POST", "/api/play"):
                if (!req.Query.TryGetValue("id", out var id)) return (400, "text/plain", Array.Empty<byte>());
                _ui.InvokeAsync(() => _play(id));
                return (204, "text/plain", Array.Empty<byte>());

            case ("POST", "/api/stop"):
                _ui.InvokeAsync(_stop);
                return (204, "text/plain", Array.Empty<byte>());

            default:
                return (404, "text/plain", "Nicht gefunden"u8.ToArray());
        }
    }

    private bool Authorized(Request req, IPAddress remote)
    {
        var now = DateTime.UtcNow;
        if (_failures.TryGetValue(remote, out var f) && f.Count >= MaxFailures && f.Until > now) return false;

        req.Headers.TryGetValue("X-Key", out var key);
        bool ok = key != null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(Token));

        if (ok) _failures.TryRemove(remote, out _);
        else _failures.AddOrUpdate(remote, (1, now + BlockTime),
            (_, old) => (old.Until > now ? old.Count + 1 : 1, now + BlockTime));
        return ok;
    }

    private static async Task Respond(NetworkStream stream, int status, string type, byte[] body, CancellationToken ct)
    {
        var reason = status switch { 200 => "OK", 204 => "No Content", 400 => "Bad Request", 401 => "Unauthorized", _ => "Not Found" };
        var head = $"HTTP/1.1 {status} {reason}\r\n" +
                   $"Content-Type: {type}\r\n" +
                   $"Content-Length: {body.Length}\r\n" +
                   "Cache-Control: no-store\r\n" +
                   "X-Content-Type-Options: nosniff\r\n" +
                   "Referrer-Policy: no-referrer\r\n" +
                   "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        if (body.Length > 0) await stream.WriteAsync(body, ct);
    }
}
