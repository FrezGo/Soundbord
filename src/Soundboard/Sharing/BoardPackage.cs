using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Soundboard.Audio;
using Soundboard.Imaging;
using Soundboard.Models;

namespace Soundboard.Sharing;

/// <summary>
/// Ein Board als eine Datei (.soundboard) zum Weitergeben: ein ZIP mit board.json und allen Audiodateien.
/// Der Empfänger importiert sie, die Dateien landen in %AppData%\Soundboard\Boards.
/// </summary>
public static class BoardPackage
{
    public const string Extension = ".soundboard";
    public const string FileFilter = "Soundboard-Board (*.soundboard)|*.soundboard";

    private const string ManifestName = "board.json";
    private const int FormatVersion = 1;
    private const long MaxManifestBytes = 1024 * 1024;
    private const long MaxTotalBytes = 2L * 1024 * 1024 * 1024; // Schutz gegen riesige/manipulierte Dateien

    public static string BoardsRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Soundboard", "Boards");

    private sealed class Manifest
    {
        public int Format { get; set; } = FormatVersion;
        public string Name { get; set; } = "";
        public List<SharedSound> Sounds { get; set; } = new();
        public List<SharedGroup> Groups { get; set; } = new();
    }

    private sealed class SharedSound
    {
        public string Name { get; set; } = "";
        public string File { get; set; } = "";
        public double Volume { get; set; } = 1.0;
        public double TrimStart { get; set; }
        public double TrimEnd { get; set; }
        public Hotkey? Hotkey { get; set; }
        /// <summary>Kachelbild im ZIP (seit v0.6, ältere Versionen ignorieren es).</summary>
        public string? Image { get; set; }
    }

    private sealed class SharedGroup
    {
        public string Name { get; set; } = "";
        public string Folder { get; set; } = "";
        public double Volume { get; set; } = 1.0;
        public GroupMode Mode { get; set; }
        public Hotkey? Hotkey { get; set; }
    }

    public sealed record ExportResult(int Sounds, int GroupFiles, List<string> Missing);

    public static ExportResult Export(Board board, string zipPath, bool includeHotkeys)
    {
        var manifest = new Manifest { Name = board.Name };
        var missing = new List<string>();
        int groupFiles = 0;
        var tmp = zipPath + ".tmp";

        using (var stream = File.Create(tmp))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            int i = 0;
            foreach (var sound in board.Sounds)
            {
                if (!File.Exists(sound.FilePath)) { missing.Add(sound.Name); continue; }
                var entry = $"sounds/{++i:000}_{SafeName(Path.GetFileName(sound.FilePath))}";
                // Audio ist meist schon komprimiert, starkes Packen bringt kaum etwas.
                zip.CreateEntryFromFile(sound.FilePath, entry, CompressionLevel.Fastest);
                string? image = null;
                if (sound.ImagePath is { } imagePath && File.Exists(imagePath) && SoundImages.IsSupported(imagePath))
                {
                    image = $"images/{i:000}{Path.GetExtension(imagePath).ToLowerInvariant()}";
                    zip.CreateEntryFromFile(imagePath, image, CompressionLevel.Fastest);
                }
                manifest.Sounds.Add(new SharedSound
                {
                    Name = sound.Name, File = entry, Volume = sound.Volume,
                    TrimStart = sound.TrimStart, TrimEnd = sound.TrimEnd,
                    Hotkey = includeHotkeys ? sound.Hotkey : null,
                    Image = image,
                });
            }

            int j = 0;
            foreach (var group in board.Groups)
            {
                var folder = $"groups/{++j:00}_{SafeName(group.Name)}/";
                foreach (var file in group.ScanFiles())
                {
                    var relative = Path.GetRelativePath(group.FolderPath, file)
                        .Split('\\', '/')
                        .Select(SafeName);
                    zip.CreateEntryFromFile(file, folder + string.Join('/', relative), CompressionLevel.Fastest);
                    groupFiles++;
                }
                manifest.Groups.Add(new SharedGroup
                {
                    Name = group.Name, Folder = folder, Volume = group.Volume, Mode = group.Mode,
                    Hotkey = includeHotkeys ? group.Hotkey : null,
                });
            }

            using var manifestStream = zip.CreateEntry(ManifestName).Open();
            JsonSerializer.Serialize(manifestStream, manifest, SettingsStore.Options);
        }

        File.Move(tmp, zipPath, true);
        return new ExportResult(manifest.Sounds.Count, groupFiles, missing);
    }

    /// <summary>Entpackt ein geteiltes Board in einen eigenen Ordner unter <see cref="BoardsRoot"/>.</summary>
    /// <exception cref="InvalidDataException">Keine gültige .soundboard-Datei.</exception>
    public static Board Import(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);

        var manifestEntry = zip.GetEntry(ManifestName)
            ?? throw new InvalidDataException("Das ist keine Soundboard-Board-Datei (board.json fehlt).");
        if (manifestEntry.Length > MaxManifestBytes)
            throw new InvalidDataException("board.json ist zu groß.");

        Manifest manifest;
        using (var s = manifestEntry.Open())
            manifest = JsonSerializer.Deserialize<Manifest>(s, SettingsStore.Options)
                ?? throw new InvalidDataException("board.json ist leer.");
        if (manifest.Format > FormatVersion)
            throw new InvalidDataException("Dieses Board wurde mit einer neueren Soundboard-Version erstellt. Bitte zuerst updaten.");

        var name = string.IsNullOrWhiteSpace(manifest.Name) ? Path.GetFileNameWithoutExtension(zipPath) : manifest.Name.Trim();
        var target = Path.GetFullPath(Path.Combine(BoardsRoot, $"{SafeName(name)}-{Guid.NewGuid().ToString("N")[..8]}"));
        Directory.CreateDirectory(target);

        long total = 0;
        string? Extract(ZipArchiveEntry entry, bool image = false)
        {
            if (!(image ? SoundImages.IsSupported(entry.FullName) : AudioFormats.IsSupported(entry.FullName))) return null;
            var dest = Path.GetFullPath(Path.Combine(target, entry.FullName));
            // Zip-Slip: nichts außerhalb des Zielordners schreiben.
            if (!dest.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
            total += entry.Length;
            if (total > MaxTotalBytes) throw new InvalidDataException("Das Board ist zu groß (über 2 GB).");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, true);
            return dest;
        }

        var board = new Board { Name = name, ImportFolder = target };
        try
        {
            foreach (var sound in manifest.Sounds)
            {
                if (zip.GetEntry(sound.File) is not { } entry || Extract(entry) is not { } path) continue;
                board.Sounds.Add(new SoundItem
                {
                    Name = string.IsNullOrWhiteSpace(sound.Name) ? Path.GetFileNameWithoutExtension(path) : sound.Name,
                    FilePath = path, Volume = Math.Clamp(sound.Volume, 0, 1.5), Hotkey = sound.Hotkey,
                    TrimStart = double.IsFinite(sound.TrimStart) ? sound.TrimStart : 0,
                    TrimEnd = double.IsFinite(sound.TrimEnd) ? sound.TrimEnd : 0,
                    ImagePath = sound.Image != null && zip.GetEntry(sound.Image) is { } imageEntry ? Extract(imageEntry, image: true) : null,
                });
            }

            foreach (var group in manifest.Groups)
            {
                var prefix = group.Folder.Replace('\\', '/');
                if (!prefix.EndsWith('/')) prefix += "/";
                var folder = Path.GetFullPath(Path.Combine(target, prefix));
                if (!folder.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;

                foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal)))
                    Extract(entry);
                Directory.CreateDirectory(folder);

                board.Groups.Add(new SoundGroup
                {
                    Name = string.IsNullOrWhiteSpace(group.Name) ? "Gruppe" : group.Name,
                    FolderPath = folder.TrimEnd(Path.DirectorySeparatorChar),
                    Volume = Math.Clamp(group.Volume, 0, 1.5), Mode = group.Mode, Hotkey = group.Hotkey,
                });
            }
        }
        catch
        {
            try { Directory.Delete(target, true); } catch { }
            throw;
        }

        return board;
    }

    /// <summary>Löscht den Ordner eines importierten Boards (nur innerhalb von <see cref="BoardsRoot"/>).</summary>
    public static void DeleteImportFolder(Board board)
    {
        if (board.ImportFolder is not { } folder) return;
        var full = Path.GetFullPath(folder);
        if (!full.StartsWith(Path.GetFullPath(BoardsRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        try { Directory.Delete(full, true); } catch { /* Datei noch in Benutzung: bleibt liegen, schadet nicht */ }
    }

    /// <summary>Macht aus beliebigem Text einen sicheren Datei-/Ordnernamen.</summary>
    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().Trim('.');
        if (clean.Length > 60)
        {
            var ext = Path.GetExtension(clean);
            clean = clean[..(60 - ext.Length)] + ext;
        }
        return clean.Length == 0 ? "board" : clean;
    }
}
