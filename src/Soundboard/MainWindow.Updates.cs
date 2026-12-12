using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace Soundboard;

/// <summary>
/// In-App-Updates über Velopack: prüft die GitHub-Releases, lädt nur die Änderungen (Delta)
/// und startet die App danach neu. Einstellungen in %AppData%\Soundboard bleiben unberührt.
/// </summary>
public partial class MainWindow
{
    private const string RepoUrl = "https://github.com/FrezGo/Soundbord";

    private UpdateManager? _updates;
    private UpdateInfo? _pendingUpdate;
    private bool _updateBusy;

    private void InitUpdates()
    {
        try
        {
            _updates = new UpdateManager(new GithubSource(RepoUrl, null, false));
        }
        catch
        {
            _updates = null;
        }

        var version = _updates?.CurrentVersion?.ToString() ?? AssemblyVersion();
        VersionButton.Content = "v" + version;

        // Nicht installiert (z.B. "dotnet run" oder alte Einzel-exe): keine Updates möglich.
        if (_updates == null || !_updates.IsInstalled)
        {
            VersionButton.ToolTip = "Updates gibt es nur in der installierten Version (Soundboard-win-Setup.exe).";
            return;
        }

        // Kurz nach dem Start leise im Hintergrund prüfen.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += async (_, _) => { timer.Stop(); await CheckForUpdatesAsync(silent: true); };
        timer.Start();
    }

    private static string AssemblyVersion()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(info)) return "?";
        var plus = info.IndexOf('+');
        return plus > 0 ? info[..plus] : info;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(silent: false);

    private async Task CheckForUpdatesAsync(bool silent)
    {
        if (_updateBusy) return;
        if (_updates == null || !_updates.IsInstalled)
        {
            if (!silent) SetStatus("Updates gibt es nur in der installierten Version. Installiere das Soundboard einmal mit „Soundboard-win-Setup.exe“ von der GitHub-Release-Seite.", StatusKind.Warning);
            return;
        }

        _updateBusy = true;
        if (!silent) SetStatus("Suche nach Updates…");
        try
        {
            var info = await _updates.CheckForUpdatesAsync();
            if (info == null)
            {
                _pendingUpdate = null;
                UpdateButton.Visibility = Visibility.Collapsed;
                if (!silent) SetStatus($"Du hast die neueste Version (v{_updates.CurrentVersion}).", StatusKind.Ok);
                return;
            }

            _pendingUpdate = info;
            UpdateButton.Content = $"Update auf v{info.TargetFullRelease.Version}";
            UpdateButton.IsEnabled = true;
            UpdateButton.Visibility = Visibility.Visible;
            SetStatus($"Neue Version v{info.TargetFullRelease.Version} verfügbar. Klicke oben auf „Update“, um sie zu installieren.", StatusKind.Ok);
        }
        catch (Exception ex)
        {
            // Beim automatischen Prüfen (z.B. offline) nicht stören.
            if (!silent) SetStatus("Konnte nicht nach Updates suchen: " + ex.Message, StatusKind.Warning);
        }
        finally
        {
            _updateBusy = false;
        }
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updates == null || _pendingUpdate == null || _updateBusy) return;
        _updateBusy = true;
        UpdateButton.IsEnabled = false;
        var target = _pendingUpdate.TargetFullRelease.Version;
        var released = false;
        try
        {
            UpdateButton.Content = "Lädt… 0 %";
            await _updates.DownloadUpdatesAsync(_pendingUpdate, p =>
                Dispatcher.InvokeAsync(() => UpdateButton.Content = $"Lädt… {p} %"));

            UpdateButton.Content = "Startet neu…";
            SetStatus($"v{target} ist geladen. Das Soundboard startet gleich neu.", StatusKind.Ok);

            // Vor dem Neustart alles sauber speichern und Geräte/Hotkeys freigeben,
            // denn ApplyUpdatesAndRestart beendet den Prozess sofort.
            _saveTimer.Stop();
            Save();
            released = true;
            _remote.Dispose();
            _hotkeys?.Dispose();
            _engine.Dispose();

            _updates.ApplyUpdatesAndRestart(_pendingUpdate.TargetFullRelease);
        }
        catch (Exception ex) when (released)
        {
            // Audio und Hotkeys sind schon freigegeben, also lieber neu starten lassen.
            UpdateButton.Content = "Bitte neu starten";
            SetStatus("Update konnte nicht angewendet werden: " + ex.Message + " Bitte das Soundboard schließen und neu öffnen.", StatusKind.Warning);
        }
        catch (Exception ex)
        {
            UpdateButton.Content = $"Update auf v{target}";
            UpdateButton.IsEnabled = true;
            SetStatus("Update fehlgeschlagen: " + ex.Message, StatusKind.Warning);
            _updateBusy = false;
        }
    }
}
