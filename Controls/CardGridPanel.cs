using Avalonia;
using Avalonia.Controls;

namespace SasCodeHub.Controls;

/// <summary>
/// Responsive card grid: stretches columns to fill the available width, flows cards in row-major order, and
/// centers an incomplete last row so no lopsided hole is left at the right edge.
/// </summary>
public class CardGridPanel : Panel
{
    public static readonly StyledProperty<double> MinItemWidthProperty =
        AvaloniaProperty.Register<CardGridPanel, double>(nameof(MinItemWidth), 330d);

    public static readonly StyledProperty<double> MaxItemWidthProperty =
        AvaloniaProperty.Register<CardGridPanel, double>(nameof(MaxItemWidth), 420d);

    public static readonly StyledProperty<double> ItemSpacingProperty =
        AvaloniaProperty.Register<CardGridPanel, double>(nameof(ItemSpacing), 16d);

    public static readonly StyledProperty<double> RowSpacingProperty =
        AvaloniaProperty.Register<CardGridPanel, double>(nameof(RowSpacing), 16d);

    static CardGridPanel()
    {
        AffectsMeasure<CardGridPanel>(
            MinItemWidthProperty,
            MaxItemWidthProperty,
            ItemSpacingProperty,
            RowSpacingProperty);
    }

    public double MinItemWidth
    {
        get => GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    public double MaxItemWidth
    {
        get => GetValue(MaxItemWidthProperty);
        set => SetValue(MaxItemWidthProperty, value);
    }

    public double ItemSpacing
    {
        get => GetValue(ItemSpacingProperty);
        set => SetValue(ItemSpacingProperty, value);
    }

    public double RowSpacing
    {
        get => GetValue(RowSpacingProperty);
        set => SetValue(RowSpacingProperty, value);
    }

    private readonly record struct LayoutInfo(int Columns, double ItemWidth, int RowCount);

    private LayoutInfo GetLayout(int itemCount, double availableWidth)
    {
        var minWidth = Math.Max(1, MinItemWidth);
        var spacing = Math.Max(0, ItemSpacing);
        var width = double.IsFinite(availableWidth) ? Math.Max(0, availableWidth) : 1240;
        var columns = Math.Max(1, (int)Math.Floor((width + spacing) / (minWidth + spacing)));
        columns = Math.Min(columns, Math.Max(1, itemCount));

        var itemWidth = (width - spacing * (columns - 1)) / columns;
        if (double.IsFinite(MaxItemWidth) && MaxItemWidth > 0 && itemWidth > MaxItemWidth)
        {
            itemWidth = MaxItemWidth;
        }

        var rowCount = (int)Math.Ceiling(itemCount / (double)columns);
        return new LayoutInfo(columns, Math.Max(0, itemWidth), rowCount);
    }

    private static int RowCount(LayoutInfo layout, int itemCount, int row)
    {
        return Math.Min(layout.Columns, itemCount - row * layout.Columns);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Children;
        if (children.Count == 0)
        {
            return default;
        }

        var layout = GetLayout(children.Count, availableSize.Width);
        var rowSpacing = Math.Max(0, RowSpacing);
        var totalHeight = 0d;
        var index = 0;
        var firstRow = true;

        for (var row = 0; row < layout.RowCount; row++)
        {
            var count = RowCount(layout, children.Count, row);
            var rowHeight = 0d;
            for (var i = 0; i < count && index < children.Count; i++, index++)
            {
                var child = children[index];
                child.Measure(new Size(layout.ItemWidth, double.PositiveInfinity));
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            }

            if (!firstRow)
            {
                totalHeight += rowSpacing;
            }

            totalHeight += rowHeight;
            firstRow = false;
        }

        var desiredWidth = double.IsFinite(availableSize.Width) ? Math.Max(availableSize.Width, 0) : layout.Columns * layout.ItemWidth + (layout.Columns - 1) * Math.Max(0, ItemSpacing);
        return new Size(desiredWidth, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = Children;
        if (children.Count == 0)
        {
            return finalSize;
        }

        var layout = GetLayout(children.Count, finalSize.Width);
        var spacing = Math.Max(0, ItemSpacing);
        var rowSpacing = Math.Max(0, RowSpacing);
        var width = double.IsFinite(finalSize.Width) ? finalSize.Width : layout.Columns * layout.ItemWidth + (layout.Columns - 1) * spacing;
        var y = 0d;
        var index = 0;

        for (var row = 0; row < layout.RowCount; row++)
        {
            var count = RowCount(layout, children.Count, row);
            var rowWidth = count * layout.ItemWidth + Math.Max(0, count - 1) * spacing;
            var x = count < layout.Columns ? (width - rowWidth) / 2 : 0;
            var rowHeight = 0d;

            for (var i = 0; i < count && index < children.Count; i++, index++)
            {
                rowHeight = Math.Max(rowHeight, children[index].DesiredSize.Height);
            }

            for (var i = 0; i < count && index - count + i < children.Count; i++)
            {
                var childIndex = index - count + i;
                var rect = new Rect(x + i * (layout.ItemWidth + spacing), y, layout.ItemWidth, rowHeight);
                children[childIndex].Arrange(rect);
            }

            y += rowHeight + rowSpacing;
        }

        return finalSize;
    }
}
