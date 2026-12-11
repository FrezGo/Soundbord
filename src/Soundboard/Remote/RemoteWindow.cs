using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;
using Soundboard.Models;
using Soundboard.Themes;

namespace Soundboard.Remote;

/// <summary>Fenster zum Ein-/Ausschalten der Handy-Fernbedienung mit QR-Code zum Verbinden.</summary>
public sealed class RemoteWindow : Window
{
    private readonly RemoteServer _server;
    private readonly AppSettings _settings;
    private readonly Action _save;

    private readonly CheckBox _enabled;
    private readonly Border _qrFrame;
    private readonly Image _qr;
    private readonly TextBox _url;
    private readonly TextBlock _status;
    private readonly StackPanel _connectPanel;

    public RemoteWindow(Window owner, RemoteServer server, AppSettings settings, Action save)
    {
        _server = server;
        _settings = settings;
        _save = save;

        Owner = owner;
        Title = "Handy als Fernbedienung";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("BgBrush");
        Foreground = (Brush)FindResource("TextBrush");
        FontFamily = (FontFamily)FindResource("UiFont");
        FontSize = 13;

        var muted = (Brush)FindResource("MutedBrush");
        var subtle = (Brush)FindResource("SubtleBrush");
        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 24) };

        // Kopf mit Schalter
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        _enabled = new CheckBox { VerticalAlignment = VerticalAlignment.Center, IsChecked = server.IsRunning };
        DockPanel.SetDock(_enabled, Dock.Right);
        head.Children.Add(_enabled);
        head.Children.Add(new TextBlock { Text = "Handy als Fernbedienung", FontSize = 16, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(head);
        panel.Children.Add(new TextBlock
        {
            Text = "Löse Sounds über eine Seite im Handy-Browser aus. Funktioniert nur im eigenen WLAN.",
            Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16),
        });

        // QR-Code + Adresse
        _connectPanel = new StackPanel();
        _qr = new Image { Width = 220, Height = 220, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_qr, BitmapScalingMode.NearestNeighbor);
        _qrFrame = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(12), Padding = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Center, Child = _qr,
        };
        _connectPanel.Children.Add(_qrFrame);
        _connectPanel.Children.Add(new TextBlock
        {
            Text = "Mit der Handy-Kamera scannen. Tipp: Seite danach zum Startbildschirm hinzufügen.",
            Foreground = subtle, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 10, 0, 12),
        });
        _url = new TextBox { IsReadOnly = true, FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 12 };
        _connectPanel.Children.Add(_url);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var copy = new Button { Content = "Link kopieren", Margin = new Thickness(0, 0, 8, 0) };
        copy.Click += (_, _) => { try { Clipboard.SetText(_url.Text); } catch { } };
        var renew = new Button
        {
            Content = "Neuen Code erzeugen",
            ToolTip = "Macht alte Links ungültig, z.B. wenn jemand anderes den QR-Code gesehen hat.",
        };
        renew.Click += (_, _) => RenewToken();
        buttons.Children.Add(copy);
        buttons.Children.Add(renew);
        _connectPanel.Children.Add(buttons);
        panel.Children.Add(_connectPanel);

        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), Foreground = muted };
        panel.Children.Add(_status);

        // Firewall-Hinweis
        panel.Children.Add(new Border
        {
            Style = (Style)FindResource("Card"), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 16, 0, 0),
            Child = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Foreground = muted, FontSize = 12,
                Text = "Handy lädt nicht? Beim ersten Einschalten fragt die Windows-Firewall nach: „Private Netzwerke“ anhaken " +
                       "und „Zugriff zulassen“ klicken. Außerdem muss dein WLAN in Windows als „Privates Netzwerk“ eingestellt sein " +
                       "(Einstellungen → Netzwerk und Internet → WLAN → Netzwerkprofiltyp).",
            },
        });

        Content = panel;
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        _enabled.Checked += (_, _) => SetEnabled(true);
        _enabled.Unchecked += (_, _) => SetEnabled(false);
        Refresh();
    }

    private void SetEnabled(bool on)
    {
        _settings.RemoteEnabled = on;
        string? error = null;
        if (on) error = _server.TryStart(_settings.RemotePort);
        else _server.Stop();
        _save();
        Refresh(error);
    }

    private void RenewToken()
    {
        _settings.RemoteToken = RemoteServer.NewToken();
        _server.Token = _settings.RemoteToken;
        _save();
        Refresh();
    }

    private void Refresh(string? error = null)
    {
        bool running = _server.IsRunning;
        _connectPanel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;

        if (error != null)
        {
            _status.Text = error;
            _status.Foreground = (Brush)FindResource("DangerBrush");
            return;
        }
        _status.Foreground = (Brush)FindResource("MutedBrush");
        if (!running)
        {
            _status.Text = "Ausgeschaltet. Schalte oben rechts ein, um den QR-Code zu sehen.";
            return;
        }

        var addresses = RemoteServer.GetLocalAddresses();
        if (addresses.Count == 0)
        {
            _connectPanel.Visibility = Visibility.Collapsed;
            _status.Text = "Kein WLAN/LAN gefunden. Ist der PC mit dem Netzwerk verbunden?";
            return;
        }

        var url = $"http://{addresses[0]}:{_server.Port}/?k={_server.Token}";
        _url.Text = url;
        _qr.Source = MakeQr(url);
        _status.Text = addresses.Count > 1
            ? $"Läuft. Klappt der QR-Code nicht, probiere im Handy-Browser eine dieser Adressen: {string.Join("  ", addresses.Skip(1).Select(a => $"http://{a}:{_server.Port}/?k={_server.Token}"))}"
            : "Läuft. Das Soundboard muss dafür geöffnet bleiben.";
    }

    private static BitmapImage MakeQr(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
