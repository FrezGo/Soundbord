using System.Windows;
using System.Windows.Media;

namespace Soundboard.Controls;

/// <summary>
/// Schneidet ein Element mit abgerundeten Ecken zu (Border.CornerRadius schneidet den Inhalt nicht ab).
/// Nutzung: ctl:RoundClip.Radius="14"
/// </summary>
public static class RoundClip
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius", typeof(double), typeof(RoundClip), new PropertyMetadata(0.0, OnRadiusChanged));

    public static double GetRadius(DependencyObject d) => (double)d.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject d, double value) => d.SetValue(RadiusProperty, value);

    private static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        element.SizeChanged -= Update;
        element.SizeChanged += Update;
        Apply(element);
    }

    private static void Update(object sender, SizeChangedEventArgs e) => Apply((FrameworkElement)sender);

    private static void Apply(FrameworkElement element)
    {
        double r = GetRadius(element);
        var clip = new RectangleGeometry(new Rect(0, 0, element.ActualWidth, element.ActualHeight), r, r);
        clip.Freeze();
        element.Clip = clip;
    }
}
