using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Soundboard.Imaging;

/// <summary>
/// Bilder für Sound-Kacheln. Ein gewähltes Bild wird nach %AppData%\Soundboard\Images kopiert,
/// damit es nicht verschwindet, wenn das Original verschoben oder gelöscht wird.
/// Geladen wird verkleinert und ohne Dateisperre (die Datei bleibt austauschbar).
/// </summary>
public static class SoundImages
{
    public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".jfif" };

    public static string FileFilter =>
        $"Bilder ({string.Join(";", Extensions.Select(x => "*" + x))})|{string.Join(";", Extensions.Select(x => "*" + x))}";

    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Soundboard", "Images");

    private const int DecodeSize = 720;   // Kacheln sind bis ~315 px groß (+8 % beim Hover), so bleibt es auch auf 200 % Skalierung scharf
    private const int RemoteSize = 320;   // fürs Handy reicht weniger

    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte[]?> RemoteCache = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Kopiert ein Bild in den App-Ordner und gibt den neuen Pfad zurück.</summary>
    /// <exception cref="IOException">Datei nicht lesbar.</exception>
    /// <exception cref="NotSupportedException">Kein lesbares Bild.</exception>
    public static string Import(string source)
    {
        // Erst prüfen, ob Windows das Bild überhaupt lesen kann.
        if (Decode(source, 16) == null) throw new NotSupportedException("Das Bild kann nicht gelesen werden.");
        Directory.CreateDirectory(Root);
        var dest = Path.Combine(Root, Guid.NewGuid().ToString("N")[..12] + Path.GetExtension(source).ToLowerInvariant());
        File.Copy(source, dest);
        return dest;
    }

    /// <summary>Löscht eine Bildkopie der App (nie Dateien außerhalb von <see cref="Root"/>).</summary>
    public static void DeleteOwned(string? path)
    {
        if (path == null) return;
        Cache.TryRemove(path, out _);
        RemoteCache.TryRemove(path, out _);
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(full); } catch { /* gerade in Benutzung: bleibt liegen, schadet nicht */ }
    }

    /// <summary>Verkleinertes, eingefrorenes Bild (oder null, wenn es fehlt / kaputt ist).</summary>
    public static ImageSource? Load(string? path) =>
        string.IsNullOrEmpty(path) ? null : Cache.GetOrAdd(path, p => Decode(p, DecodeSize));

    /// <summary>JPEG-Vorschau fürs Handy.</summary>
    public static byte[]? RemoteJpeg(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        return RemoteCache.GetOrAdd(path, p =>
        {
            if (Decode(p, RemoteSize) is not BitmapSource bitmap) return null;
            var encoder = new JpegBitmapEncoder { QualityLevel = 82 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        });
    }

    private static BitmapSource? Decode(string path, int size)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // Datei danach nicht gesperrt
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = size;
            image.EndInit();
            // Hochformat: lieber die kurze Seite auf size bringen, damit „füllen“ scharf bleibt.
            if (image.PixelHeight < size && image.PixelWidth >= size && image.PixelHeight > 0)
            {
                var tall = new BitmapImage();
                tall.BeginInit();
                tall.CacheOption = BitmapCacheOption.OnLoad;
                tall.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                tall.UriSource = new Uri(path);
                tall.DecodePixelHeight = size;
                tall.EndInit();
                image = tall;
            }
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Bildpfad → verkleinertes Bild für die Oberfläche.</summary>
public sealed class ImagePathConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        SoundImages.Load(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Name → dunkler Farbverlauf für Kacheln ohne Bild. Gleicher Name, gleiche Farbe.</summary>
public sealed class NameToGradientConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var name = value as string ?? "";
        uint hash = 2166136261;
        foreach (char c in name) hash = (hash ^ c) * 16777619;
        double hue = hash % 360;

        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
        brush.GradientStops.Add(new GradientStop(FromHsl(hue, 0.45, 0.30), 0));
        brush.GradientStops.Add(new GradientStop(FromHsl((hue + 40) % 360, 0.40, 0.12), 1));
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static Color FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
