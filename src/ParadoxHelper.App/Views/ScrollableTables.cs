using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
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
    public void Register(AvaloniaRenderer renderer) => renderer.ReplaceOrAdd<TableRenderer>(new Renderer());

    private sealed class Renderer : AvaloniaObjectRenderer<Table>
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
            renderer.WriteBlock(new TableScroller(grid));
        }
    }

    // Not a ScrollViewer: the library's text selection looks for tables through panels only.
    private sealed class TableScroller : Panel
    {
        private const double ColumnWidth = 90;
        private const double WheelStep = 50;
        private readonly Grid grid;
        private readonly ScrollBar bar = new() { Orientation = Orientation.Horizontal, AllowAutoHide = false, Visibility = ScrollBarVisibility.Visible };

        public TableScroller(Grid grid)
        {
            this.grid = grid;
            ClipToBounds = true;
            Children.Add(grid);
            Children.Add(bar);
            bar.ValueChanged += (_, _) => InvalidateArrange();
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
