using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ParadoxHelper.App.Overlay;

internal static class OverlaySmokeSample
{
    public static Control CreatePanel()
    {
        var title = new TextBlock
        {
            Text = "ParadoxHelper overlay (smoke)",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
        };

        var checklist = new StackPanel { Spacing = 4 };
        checklist.Children.Add(MakeLine("☑ Rakaly present"));
        checklist.Children.Add(MakeLine("☐ Snapshot loaded"));
        checklist.Children.Add(MakeLine("☑ Hotkey registered"));

        var alert = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(180, 180, 40, 40)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Child = new TextBlock
            {
                Text = "Alert: sample advisory line for smoke test",
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
            },
        };

        var root = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(160, 20, 24, 36)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16),
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            MaxWidth = 420,
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    title,
                    checklist,
                    alert,
                    new TextBlock
                    {
                        Text = "Ctrl+Shift+Space toggle visibility · Ctrl+Shift+I toggle clicks",
                        Foreground = Brushes.LightGray,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            },
        };

        return new Panel
        {
            Children = { root },
        };
    }

    private static TextBlock MakeLine(string text) =>
        new()
        {
            Text = text,
            Foreground = Brushes.White,
            FontSize = 14,
        };
}