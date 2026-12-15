using Microsoft.Win32;

namespace Soundboard.Startup;

/// <summary>
/// „Mit Windows starten“ über den Eintrag HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// Braucht keine Adminrechte und erscheint im Task-Manager unter „Autostart-Apps“.
/// </summary>
public static class Autostart
{
    /// <summary>Kommandozeilen-Schalter, mit dem Windows die App beim Anmelden startet (dann minimiert).</summary>
    public const string Argument = "--autostart";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Soundboard";
    // Hier merkt sich Windows, wenn der Eintrag im Task-Manager („Autostart-Apps“) deaktiviert wurde.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>true, wenn diese Sitzung von Windows beim Anmelden gestartet wurde.</summary>
    public static bool LaunchedAtLogin { get; } =
        Environment.GetCommandLineArgs().Skip(1).Any(a => string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase));

    private static string? Command =>
        Environment.ProcessPath is { Length: > 0 } exe ? $"\"{exe}\" {Argument}" : null;

    /// <summary>Schreibt oder löscht den Autostart-Eintrag. Ein veralteter Pfad (z. B. nach Verschieben der exe) wird dabei erneuert.</summary>
    /// <returns>false, wenn die Registry nicht geschrieben werden konnte.</returns>
    /// <param name="reenable">Nutzer hat es gerade selbst eingeschaltet: eine Sperre aus dem Task-Manager mit aufheben.</param>
    public static bool Apply(bool enabled, bool reenable = false)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (key == null) return false;
            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }
            if (Command is not string command) return false;
            if (!string.Equals(key.GetValue(ValueName) as string, command, StringComparison.OrdinalIgnoreCase))
                key.SetValue(ValueName, command, RegistryValueKind.String);
            if (reenable)
            {
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
                approved?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
