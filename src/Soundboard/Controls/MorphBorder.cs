using System.Windows;
using System.Windows.Controls;

namespace Soundboard.Controls;

/// <summary>
/// Rahmen, der seine Form fließend wechseln kann (Material 3 Expressive „shape morph“):
/// Morph = 0 ist die Ruheform (RestRadius), Morph = 1 die zweite Form (MorphRadius).
/// Ein negativer Radius heißt „voll rund“ (halbe Höhe, also Pille bzw. Kreis), passend zur aktuellen Größe.
/// Morph ist ein normaler double und lässt sich in Storyboards animieren, auch mit federnden Easings.
/// </summary>
public class MorphBorder : Border
{
    public static readonly DependencyProperty MorphProperty = DependencyProperty.Register(
        nameof(Morph), typeof(double), typeof(MorphBorder), new PropertyMetadata(0.0, OnShapeChanged));

    public static readonly DependencyProperty RestRadiusProperty = DependencyProperty.Register(
        nameof(RestRadius), typeof(double), typeof(MorphBorder), new PropertyMetadata(-1.0, OnShapeChanged));

    public static readonly DependencyProperty MorphRadiusProperty = DependencyProperty.Register(
        nameof(MorphRadius), typeof(double), typeof(MorphBorder), new PropertyMetadata(10.0, OnShapeChanged));

    public double Morph { get => (double)GetValue(MorphProperty); set => SetValue(MorphProperty, value); }
    public double RestRadius { get => (double)GetValue(RestRadiusProperty); set => SetValue(RestRadiusProperty, value); }
    public double MorphRadius { get => (double)GetValue(MorphRadiusProperty); set => SetValue(MorphRadiusProperty, value); }

    private static void OnShapeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((MorphBorder)d).UpdateRadius();

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateRadius();
    }

    private void UpdateRadius()
    {
        double full = Math.Min(ActualWidth, ActualHeight) / 2;
        if (full <= 0) return;
        double rest = RestRadius < 0 ? full : Math.Min(RestRadius, full);
        double target = MorphRadius < 0 ? full : Math.Min(MorphRadius, full);
        // Federnde Easings schießen kurz über 0..1 hinaus; der Radius bleibt trotzdem im gültigen Bereich.
        double r = Math.Clamp(rest + (target - rest) * Morph, 0, full);
        CornerRadius = new CornerRadius(r);
    }
}
