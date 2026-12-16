using System;
using System.Windows;
using System.Windows.Controls;

namespace HuntersPracticeTool;

/// <summary>
/// Like a UniformGrid, but fills top to bottom first, then left to right
/// (Romain: lists should read down each column, not across rows).
/// </summary>
public class ColumnFirstGrid : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(ColumnFirstGrid),
        new FrameworkPropertyMetadata(2, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    private int VisibleCount()
    {
        int n = 0;
        foreach (UIElement c in InternalChildren) if (c.Visibility != Visibility.Collapsed) n++;
        return n;
    }

    private (int cols, int rows) Shape()
    {
        int n = VisibleCount();
        int cols = Math.Max(1, Columns);
        int rows = Math.Max(1, (n + cols - 1) / cols);
        return (cols, rows);
    }

    protected override Size MeasureOverride(Size available)
    {
        var (cols, rows) = Shape();
        var cell = new Size(
            double.IsInfinity(available.Width) ? double.PositiveInfinity : available.Width / cols,
            double.IsInfinity(available.Height) ? double.PositiveInfinity : available.Height / rows);
        double w = 0, h = 0;
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(cell);
            if (c.Visibility == Visibility.Collapsed) continue;
            w = Math.Max(w, c.DesiredSize.Width);
            h = Math.Max(h, c.DesiredSize.Height);
        }
        return new Size(w * cols, h * rows);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (cols, rows) = Shape();
        double cw = final.Width / cols, ch = final.Height / rows;
        int i = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (c.Visibility == Visibility.Collapsed) { c.Arrange(new Rect()); continue; }
            int col = i / rows, row = i % rows;
            c.Arrange(new Rect(col * cw, row * ch, cw, ch));
            i++;
        }
        return final;
    }
}
