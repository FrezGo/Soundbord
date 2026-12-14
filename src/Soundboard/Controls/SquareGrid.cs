using System.Windows;
using System.Windows.Controls;

namespace Soundboard.Controls;

/// <summary>
/// Raster aus exakt quadratischen Kacheln: so viele Spalten wie mit <see cref="MinTileSize"/> passen,
/// die Kacheln wachsen dann gleichmäßig, bis die Breite gefüllt ist.
/// </summary>
public sealed class SquareGrid : Panel
{
    public static readonly DependencyProperty MinTileSizeProperty = DependencyProperty.Register(
        nameof(MinTileSize), typeof(double), typeof(SquareGrid),
        new FrameworkPropertyMetadata(150.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(SquareGrid),
        new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinTileSize { get => (double)GetValue(MinTileSizeProperty); set => SetValue(MinTileSizeProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    private (int Columns, double Tile) Layout(double width)
    {
        if (double.IsInfinity(width) || width <= 0) return (Math.Max(1, InternalChildren.Count), MinTileSize);
        int columns = Math.Max(1, (int)((width + Gap) / (MinTileSize + Gap)));
        double tile = Math.Floor((width - Gap * (columns - 1)) / columns);
        return (columns, Math.Max(1, tile));
    }

    protected override Size MeasureOverride(Size available)
    {
        var (columns, tile) = Layout(available.Width);
        foreach (UIElement child in InternalChildren) child.Measure(new Size(tile, tile));
        int rows = (InternalChildren.Count + columns - 1) / columns;
        double width = double.IsInfinity(available.Width) ? columns * tile + (columns - 1) * Gap : available.Width;
        return new Size(width, rows == 0 ? 0 : rows * tile + (rows - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (columns, tile) = Layout(final.Width);
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            int row = i / columns, col = i % columns;
            InternalChildren[i].Arrange(new Rect(col * (tile + Gap), row * (tile + Gap), tile, tile));
        }
        return final;
    }
}
