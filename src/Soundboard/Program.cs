using Velopack;

namespace Soundboard;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Muss als Erstes laufen: Velopack erledigt hier Installation, Updates und Deinstallation
        // (startet dabei kurz die App mit Sonderargumenten und beendet sie gleich wieder).
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        Themes.ThemeManager.ApplyAtStartup(app); // gewähltes Design laden, bevor das Hauptfenster entsteht
        app.Run();
    }
}
