using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Markdig.Extensions.Tables;
using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;

namespace ParadoxHelper.App.Views;

/// <summary>
/// The library splits the available width between table columns, however many there are. This keeps each column
/// readable and scrolls the table sideways when they do not fit.
/// </summary>
internal sealed class ScrollableTables : IMarkViewExtension
{
    // A streaming table is built anew on each update; its position in the answer finds where it was scrolled to.
    private readonly Dictionary<int, double> offsets = [];

    public void Register(AvaloniaRenderer renderer) => renderer.ReplaceOrAdd<TableRenderer>(new Renderer(offsets));

    private sealed class Renderer(Dictionary<int, double> offsets) : AvaloniaObjectRenderer<Table>
    {
        private readonly TableRenderer inner = new();

        protected override void Write(AvaloniaRenderer renderer, Table table)
        {
            var holder = new StackPanel();
            renderer.Push(holder);
            inner.Write(renderer, table);
            renderer.Pop();
            var grid = (Grid)holder.Children[0];
            holder.Children.Clear();
            var start = table.Span.Start;
            renderer.WriteBlock(new TableScroller(grid, offsets.GetValueOrDefault(start), offset => offsets[start] = offset));
        }
    }

    // The library takes pointer events for text selection on their way down to a scroll bar.
    // The viewer hides them from it, and the table gives them back to the bar.
    public static void KeepPointerInBars(Control viewer) => RouteBarPointer(viewer, handled: true);

    private static void RouteBarPointer(Control control, bool handled)
    {
        Route<PointerPressedEventArgs>(InputElement.PointerPressedEvent);
        Route<PointerEventArgs>(InputElement.PointerMovedEvent);
        Route<PointerReleasedEventArgs>(InputElement.PointerReleasedEvent);

        void Route<T>(RoutedEvent<T> routed) where T : PointerEventArgs => control.AddHandler(routed, (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<ScrollBar>(true)?.GetVisualParent() is TableScroller)
                e.Handled = handled;
        }, RoutingStrategies.Tunnel, handledEventsToo: !handled);
    }

    // Not a ScrollViewer: the library's text selection looks for tables through panels only.
    public sealed class TableScroller : Panel
    {
        private const double ColumnWidth = 90;
        private const double WheelStep = 50;
        private readonly Grid grid;
        private readonly ScrollBar bar = new() { Orientation = Orientation.Horizontal, AllowAutoHide = false, Visibility = ScrollBarVisibility.Visible };
        private double? restore;

        public TableScroller(Grid grid, double offset, Action<double> scrolled)
        {
            this.grid = grid;
            restore = offset;
            ClipToBounds = true;
            Children.Add(grid);
            Children.Add(bar);
            RouteBarPointer(this, handled: false);
            bar.ValueChanged += (_, _) =>
            {
                if (restore is null) scrolled(bar.Value);
                InvalidateArrange();
            };
        }

        /// <summary>Scrolls just enough to show a span given in this control's coordinates.</summary>
        public void Reveal(double left, double right)
        {
            if (left < 0) bar.Value += left;
            else if (right > Bounds.Width) bar.Value += Math.Min(left, right - Bounds.Width);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var minimum = grid.ColumnDefinitions.Count * ColumnWidth;
            var width = double.IsFinite(availableSize.Width) ? availableSize.Width : minimum;
            grid.Width = Math.Max(width, minimum);
            grid.Measure(Size.Infinity);
            bar.IsVisible = grid.Width > width;
            bar.Measure(availableSize);
            return new(width, grid.DesiredSize.Height + (bar.IsVisible ? bar.DesiredSize.Height : 0));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            bar.Maximum = Math.Max(0, grid.Width - finalSize.Width);
            bar.ViewportSize = finalSize.Width;
            if (restore is { } offset)
            {
                bar.Value = offset;
                restore = null;
            }
            grid.Arrange(new(-bar.Value, 0, grid.Width, grid.DesiredSize.Height));
            bar.Arrange(new(0, grid.DesiredSize.Height, finalSize.Width, bar.DesiredSize.Height));
            return finalSize;
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            var delta = e.Delta.X != 0 ? e.Delta.X : e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? e.Delta.Y : 0;
            if (!bar.IsVisible || delta == 0) return;
            bar.Value -= delta * WheelStep;
            e.Handled = true;
        }
    }
}
