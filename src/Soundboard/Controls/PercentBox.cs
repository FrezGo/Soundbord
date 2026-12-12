using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Soundboard.Controls;

/// <summary>
/// Prozentanzeige für Lautstärken, in die man reinklicken und einen genauen Wert tippen kann.
/// Value ist der Faktor wie beim Slider (0.8 = 80 %). Enter oder Wegklicken übernimmt, Esc verwirft,
/// Pfeiltasten hoch/runter ändern um 1 % (mit Umschalt um 10 %).
/// </summary>
public class PercentBox : TextBox
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(PercentBox),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((PercentBox)d).ShowValue()));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(PercentBox), new PropertyMetadata(1.5));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public PercentBox()
    {
        SetResourceReference(StyleProperty, typeof(TextBox)); // dunkler TextBox-Stil aus dem Theme
        TextAlignment = TextAlignment.Right;
        Padding = new Thickness(4, 1, 4, 1);
        Cursor = Cursors.IBeam;
        ToolTip = "Klicken und genauen Wert eintippen (Enter übernimmt)";
        ShowValue();
    }

    private void ShowValue()
    {
        if (IsKeyboardFocused) return;
        Text = Math.Round(Value * 100).ToString(CultureInfo.InvariantCulture) + " %";
    }

    private void Commit()
    {
        var raw = Text.Replace("%", "").Replace(',', '.').Trim();
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
            Value = Math.Clamp(percent, 0, Maximum * 100) / 100.0;
        ShowValue();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Text = Math.Round(Value * 100).ToString(CultureInfo.InvariantCulture);
        SelectAll();
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        // Erster Klick: fokussieren und alles markieren, statt den Cursor irgendwo hinzusetzen.
        if (!IsKeyboardFocusWithin)
        {
            e.Handled = true;
            Focus();
        }
        base.OnPreviewMouseLeftButtonDown(e);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Commit();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                Commit();
                SelectAll();
                return;
            case Key.Escape:
                e.Handled = true;
                Text = Math.Round(Value * 100).ToString(CultureInfo.InvariantCulture);
                SelectAll();
                return;
            case Key.Up:
            case Key.Down:
                e.Handled = true;
                Commit();
                double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 0.10 : 0.01;
                Value = Math.Clamp(Math.Round((Value + (e.Key == Key.Up ? step : -step)) * 100) / 100, 0, Maximum);
                Text = Math.Round(Value * 100).ToString(CultureInfo.InvariantCulture);
                SelectAll();
                return;
        }
        base.OnPreviewKeyDown(e);
    }
}
