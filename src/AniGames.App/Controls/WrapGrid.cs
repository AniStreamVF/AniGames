using System.Windows;
using System.Windows.Controls;

namespace AniGames.App.Controls;

/// <summary>
/// Grille qui centre chaque élément dans sa cellule (colonnes fixes) et centre
/// automatiquement la grille : plus propre qu'un WrapPanel pour un écran console.
/// </summary>
public sealed class WrapGrid : Panel
{
    public static readonly DependencyProperty ColumnsProperty =
        DependencyProperty.Register(nameof(Columns), typeof(int), typeof(WrapGrid),
            new PropertyMetadata(4, OnLayoutInvalidated));

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    private static void OnLayoutInvalidated(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((UIElement)d).InvalidateMeasure();

    protected override Size MeasureOverride(Size availableSize)
    {
        int cols = Math.Max(1, Columns);
        var cell = new Size(availableSize.Width / cols, double.PositiveInfinity);
        double height = 0, rowH = 0;
        int col = 0;
        foreach (UIElement child in Children)
        {
            child.Measure(cell);
            rowH = Math.Max(rowH, child.DesiredSize.Height);
            if (++col == cols) { height += rowH; rowH = 0; col = 0; }
        }
        if (col > 0) height += rowH;
        return new Size(availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int cols = Math.Max(1, Columns);
        double cellW = finalSize.Width / cols;
        double x = 0, y = 0, rowH = 0;
        int col = 0;
        foreach (UIElement child in Children)
        {
            double w = child.DesiredSize.Width;
            child.Arrange(new Rect(x + (cellW - w) / 2, y, w, child.DesiredSize.Height));
            rowH = Math.Max(rowH, child.DesiredSize.Height);
            x += cellW;
            if (++col == cols) { x = 0; y += rowH; rowH = 0; col = 0; }
        }
        return finalSize;
    }
}