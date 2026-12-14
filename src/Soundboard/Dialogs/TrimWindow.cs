using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Soundboard.Audio;
using Soundboard.Models;
using Soundboard.Themes;

namespace Soundboard.Dialogs;

/// <summary>
/// Fenster zum Zuschneiden eines Sounds: Wellenform mit zwei Markern (Start/Ende), Vorhören auf den Kopfhörern.
/// Nicht-destruktiv: gespeichert werden nur Start und Ende im Sound-Eintrag, die Datei bleibt unverändert.
/// </summary>
public sealed class TrimWindow : Window
{
    private const string PreviewKey = "trim-preview";
    private const double MinLength = 0.05;

    private readonly AudioEngine _engine;
    private readonly SoundItem _item;
    private readonly WaveformView _wave;
    private readonly TextBox _startBox;
    private readonly TextBox _endBox;
    private readonly TextBlock _info;
    private readonly Button _previewButton;
    private readonly Button _saveButton;
    private readonly Button _silenceButton;
    private readonly Button _resetButton;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _previewClock = new();

    private CachedSound? _sound;
    private double _duration;
    private double _previewFrom;
    private double _previewLength;
    private bool _previewing;

    private TrimWindow(Window owner, AudioEngine engine, SoundItem item)
    {
        _engine = engine;
        _item = item;

        Owner = owner;
        Title = "Zuschneiden: " + item.Name;
        Width = 680;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("BgBrush");
        Foreground = (Brush)FindResource("TextBrush");
        FontFamily = (FontFamily)FindResource("UiFont");
        FontSize = 13;

        var muted = (Brush)FindResource("MutedBrush");
        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 24) };

        panel.Children.Add(new TextBlock
        {
            Text = item.Name, FontSize = 16, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 4),
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Zieh die beiden Marker auf Anfang und Ende. Die Originaldatei bleibt unverändert.",
            Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14),
        });

        _wave = new WaveformView
        {
            Height = 150,
            Background = (Brush)FindResource("CardBrush"),
            WaveBrush = (Brush)FindResource("AccentBrush"),
            DimBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0x0E, 0x0E, 0x10)),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            HandleBrush = (Brush)FindResource("TextBrush"),
            PlayheadBrush = (Brush)FindResource("MutedBrush"),
            Cursor = Cursors.SizeWE,
            IsEnabled = false,
        };
        _wave.SelectionChanged += (_, _) => { StopPreview(); ShowSelection(); };
        panel.Children.Add(_wave);

        // Start / Ende / Länge
        var times = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        times.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        times.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        times.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _startBox = TimeBox();
        _endBox = TimeBox();
        times.Children.Add(Labeled("Start", _startBox, 0));
        times.Children.Add(Labeled("Ende", _endBox, 1));
        _info = new TextBlock
        {
            Text = "Lade Sound…", Foreground = muted, VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 6),
            FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 12,
        };
        Grid.SetColumn(_info, 2);
        times.Children.Add(_info);
        panel.Children.Add(times);

        // Werkzeuge
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        _previewButton = new Button { Content = "▶  Anhören", MinWidth = 120, IsEnabled = false, ToolTip = "Ausschnitt auf den Kopfhörern anhören (Leertaste)" };
        _previewButton.Click += (_, _) => TogglePreview();
        _silenceButton = new Button
        {
            Content = "Stille entfernen", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = false, ToolTip = "Leise Stellen am Anfang und Ende automatisch abschneiden",
        };
        _silenceButton.Click += (_, _) => TrimSilence();
        _resetButton = new Button
        {
            Content = "Zurücksetzen", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(4, 0, 0, 0),
            IsEnabled = false, ToolTip = "Ganzen Sound verwenden",
        };
        _resetButton.Click += (_, _) => SetSelection(0, _duration);
        tools.Children.Add(_previewButton);
        tools.Children.Add(_silenceButton);
        tools.Children.Add(_resetButton);
        panel.Children.Add(tools);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        _saveButton = new Button { Content = "Speichern", IsDefault = true, MinWidth = 90, IsEnabled = false, Style = (Style)FindResource("PrimaryButton") };
        _saveButton.Click += (_, _) => Save();
        buttons.Children.Add(cancel);
        buttons.Children.Add(_saveButton);
        panel.Children.Add(buttons);

        Content = panel;

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
        _timer.Tick += (_, _) => UpdatePlayhead();

        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) => StopPreview();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <returns>true, wenn gespeichert wurde.</returns>
    public static bool Edit(Window owner, AudioEngine engine, SoundItem item) =>
        new TrimWindow(owner, engine, item).ShowDialog() == true;

    private async Task LoadAsync()
    {
        float[] peaks;
        try
        {
            var path = _item.FilePath;
            var (sound, computed) = await Task.Run(() =>
            {
                var s = _engine.Load(path);
                return (s, WaveformView.ComputePeaks(s.Data, 1200));
            });
            _sound = sound;
            peaks = computed;
            _duration = sound.Duration.TotalSeconds;
        }
        catch (Exception ex)
        {
            _info.Text = "Konnte nicht geladen werden: " + ex.Message;
            return;
        }

        _wave.Peaks = peaks;
        _wave.Duration = _duration;
        double start = Math.Min(_item.TrimStart, _duration);
        double end = _item.TrimEnd > 0 ? Math.Min(_item.TrimEnd, _duration) : _duration;
        if (end - start < MinLength) (start, end) = (0, _duration);
        _wave.IsEnabled = _previewButton.IsEnabled = _silenceButton.IsEnabled = _resetButton.IsEnabled = _saveButton.IsEnabled = true;
        SetSelection(start, end);
    }

    // ---------- Auswahl ----------

    private void SetSelection(double start, double end)
    {
        StopPreview();
        start = Math.Clamp(start, 0, Math.Max(0, _duration - MinLength));
        end = Math.Clamp(end, start + MinLength, _duration);
        _wave.SetSelection(start, end);
        ShowSelection();
    }

    private void ShowSelection()
    {
        if (!_startBox.IsKeyboardFocused) _startBox.Text = Format(_wave.Start);
        if (!_endBox.IsKeyboardFocused) _endBox.Text = Format(_wave.End);
        _info.Text = $"Länge {Format(_wave.End - _wave.Start)} s  /  gesamt {Format(_duration)} s";
    }

    private void CommitBoxes()
    {
        if (_sound == null) return;
        double start = Parse(_startBox.Text) ?? _wave.Start;
        double end = Parse(_endBox.Text) ?? _wave.End;
        if (end <= start) end = Math.Min(_duration, start + MinLength);
        SetSelection(start, end);
        _startBox.Text = Format(_wave.Start);
        _endBox.Text = Format(_wave.End);
    }

    /// <summary>Schneidet leise Stellen am Anfang und Ende ab (unter ca. -40 dB).</summary>
    private void TrimSilence()
    {
        if (_sound == null) return;
        const float threshold = 0.01f;
        var data = _sound.Data;
        int first = Array.FindIndex(data, x => Math.Abs(x) > threshold);
        int last = Array.FindLastIndex(data, x => Math.Abs(x) > threshold);
        if (first < 0 || last <= first)
        {
            _info.Text = "Keine leisen Ränder gefunden.";
            return;
        }
        const double perSecond = 48000 * 2;
        SetSelection(Math.Max(0, first / perSecond - 0.02), Math.Min(_duration, last / perSecond + 0.08));
    }

    // ---------- Vorhören ----------

    private void TogglePreview()
    {
        if (_previewing) StopPreview();
        else StartPreview();
    }

    private void StartPreview()
    {
        if (_sound == null) return;
        try
        {
            _engine.Stop(PreviewKey);
            _engine.Play(_item.FilePath, (float)_item.Volume, PreviewKey, _wave.Start, _wave.End, monitorOnly: true);
        }
        catch (Exception ex)
        {
            _info.Text = "Abspielen fehlgeschlagen: " + ex.Message;
            return;
        }
        _previewFrom = _wave.Start;
        _previewLength = _wave.End - _wave.Start;
        _previewing = true;
        _previewButton.Content = "■  Stopp";
        _previewClock.Restart();
        _timer.Start();
    }

    private void StopPreview()
    {
        if (!_previewing) return;
        _previewing = false;
        _engine.Stop(PreviewKey);
        _timer.Stop();
        _previewClock.Reset();
        _wave.Playhead = -1;
        _previewButton.Content = "▶  Anhören";
    }

    private void UpdatePlayhead()
    {
        double t = _previewClock.Elapsed.TotalSeconds;
        if (t >= _previewLength || !_engine.IsPlaying(PreviewKey))
        {
            StopPreview();
            return;
        }
        _wave.Playhead = _previewFrom + t;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not TextBox && _sound != null)
        {
            TogglePreview();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is TextBox)
        {
            CommitBoxes();
            e.Handled = true;
        }
    }

    // ---------- Speichern ----------

    private void Save()
    {
        if (_sound == null) return;
        if (_startBox.IsKeyboardFocused || _endBox.IsKeyboardFocused) CommitBoxes();
        StopPreview();
        // Fast am Rand = gar nicht zugeschnitten, damit "ganzer Sound" als 0/0 gespeichert wird.
        double start = _wave.Start <= 0.005 ? 0 : Math.Round(_wave.Start, 3);
        double end = _wave.End >= _duration - 0.005 ? 0 : Math.Round(_wave.End, 3);
        _item.TrimStart = start;
        _item.TrimEnd = end;
        DialogResult = true;
    }

    // ---------- Hilfen ----------

    private TextBox TimeBox()
    {
        var box = new TextBox
        {
            Width = 90, TextAlignment = TextAlignment.Right, FontFamily = (FontFamily)FindResource("MonoFont"),
            BorderBrush = (Brush)FindResource("BorderBrush"), IsEnabled = true,
            ToolTip = "Sekunden, z. B. 1,25 (Enter übernimmt)",
        };
        box.LostKeyboardFocus += (_, _) => CommitBoxes();
        return box;
    }

    private UIElement Labeled(string label, TextBox box, int column)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        stack.Children.Add(new TextBlock { Text = label + " (s)", Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(box);
        Grid.SetColumn(stack, column);
        return stack;
    }

    private static string Format(double seconds) => seconds.ToString("0.00", CultureInfo.CurrentCulture);

    private static double? Parse(string text)
    {
        text = text.Trim().TrimEnd('s', ' ').Replace(',', '.');
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
    }
}

/// <summary>Zeichnet eine Wellenform mit Auswahlbereich (zwei ziehbare Marker) und optionaler Abspielposition.</summary>
public sealed class WaveformView : FrameworkElement
{
    private float[] _peaks = Array.Empty<float>();
    private double _playhead = -1;
    private int _dragging; // 0 = nichts, 1 = Start, 2 = Ende

    public Brush Background { get; set; } = Brushes.Black;
    public Brush WaveBrush { get; set; } = Brushes.White;
    public Brush DimBrush { get; set; } = Brushes.Black;
    public Brush BorderBrush { get; set; } = Brushes.Gray;
    public Brush HandleBrush { get; set; } = Brushes.White;
    public Brush PlayheadBrush { get; set; } = Brushes.Gray;

    public double Duration { get; set; }
    public double Start { get; private set; }
    public double End { get; private set; }

    public float[] Peaks
    {
        get => _peaks;
        set { _peaks = value; InvalidateVisual(); }
    }

    /// <summary>Abspielposition in Sekunden, -1 = ausblenden.</summary>
    public double Playhead
    {
        get => _playhead;
        set { _playhead = value; InvalidateVisual(); }
    }

    public event EventHandler? SelectionChanged;

    public void SetSelection(double start, double end)
    {
        Start = start;
        End = end;
        InvalidateVisual();
    }

    /// <summary>Lautester Wert je Abschnitt (beide Kanäle zusammen), für die Anzeige.</summary>
    public static float[] ComputePeaks(float[] data, int bins)
    {
        var peaks = new float[bins];
        if (data.Length == 0) return peaks;
        double perBin = (double)data.Length / bins;
        for (int b = 0; b < bins; b++)
        {
            int from = (int)(b * perBin), to = Math.Min(data.Length, (int)((b + 1) * perBin));
            float max = 0;
            for (int i = from; i < to; i++)
            {
                float v = Math.Abs(data[i]);
                if (v > max) max = v;
            }
            peaks[b] = Math.Min(1f, max);
        }
        return peaks;
    }

    private double ToX(double seconds) => Duration <= 0 ? 0 : seconds / Duration * ActualWidth;
    private double ToSeconds(double x) => Duration <= 0 ? 0 : Math.Clamp(x / ActualWidth, 0, 1) * Duration;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var bounds = new Rect(0, 0, w, h);
        dc.DrawRoundedRectangle(Background, new Pen(BorderBrush, 1), bounds, 8, 8);
        if (_peaks.Length == 0 || Duration <= 0) return;

        dc.PushClip(new RectangleGeometry(bounds, 8, 8));

        // Wellenform als gespiegelte Balken um die Mittellinie
        double mid = h / 2, half = h / 2 - 10;
        int columns = Math.Max(1, (int)(w / 2));
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            for (int c = 0; c < columns; c++)
            {
                int from = c * _peaks.Length / columns, to = Math.Max(from + 1, (c + 1) * _peaks.Length / columns);
                float peak = 0;
                for (int i = from; i < to && i < _peaks.Length; i++) peak = Math.Max(peak, _peaks[i]);
                double amp = Math.Max(0.5, peak * half);
                double x = c * 2;
                ctx.BeginFigure(new Point(x, mid - amp), true, true);
                ctx.LineTo(new Point(x + 1.2, mid - amp), false, false);
                ctx.LineTo(new Point(x + 1.2, mid + amp), false, false);
                ctx.LineTo(new Point(x, mid + amp), false, false);
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(WaveBrush, null, geometry);

        // Abgeschnittene Bereiche abdunkeln
        double sx = ToX(Start), ex = ToX(End);
        if (sx > 0) dc.DrawRectangle(DimBrush, null, new Rect(0, 0, sx, h));
        if (ex < w) dc.DrawRectangle(DimBrush, null, new Rect(ex, 0, w - ex, h));

        // Marker mit Griff oben
        foreach (var x in new[] { sx, ex })
        {
            double px = Math.Clamp(x, 1, w - 1);
            dc.DrawRectangle(HandleBrush, null, new Rect(px - 1, 0, 2, h));
            dc.DrawRoundedRectangle(HandleBrush, null, new Rect(px - 5, 0, 10, 16), 3, 3);
        }

        if (_playhead >= 0)
            dc.DrawRectangle(PlayheadBrush, null, new Rect(Math.Clamp(ToX(_playhead), 0, w - 1), 0, 1.5, h));

        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Duration <= 0) return;
        double x = e.GetPosition(this).X;
        // Den näheren Marker greifen und sofort dorthin setzen.
        _dragging = Math.Abs(x - ToX(Start)) <= Math.Abs(x - ToX(End)) ? 1 : 2;
        MoveHandle(x);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging != 0) MoveHandle(e.GetPosition(this).X);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragging = 0;
        ReleaseMouseCapture();
    }

    private void MoveHandle(double x)
    {
        const double min = 0.05;
        double t = ToSeconds(x);
        if (_dragging == 1) Start = Math.Clamp(t, 0, Math.Max(0, End - min));
        else End = Math.Clamp(t, Math.Min(Duration, Start + min), Duration);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
