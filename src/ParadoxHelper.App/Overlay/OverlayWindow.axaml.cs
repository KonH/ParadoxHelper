using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Overlay;

public partial class OverlayWindow : Window
{
    private bool _interactive;
    private IntPtr _hwnd;

    public OverlayWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
    }

    public bool InteractiveMode
    {
        get => _interactive;
        set
        {
            if (_interactive == value)
            {
                return;
            }

            _interactive = value;
            IsHitTestVisible = value;
            if (_hwnd != IntPtr.Zero && OperatingSystem.IsWindows())
            {
                Win32OverlayWindowHelper.SetClickThrough(_hwnd, !value);
            }
        }
    }

    public void SetContent(Control content) => HostContent.Content = content;

    public IntPtr GetWindowHandle() => _hwnd;

    public void ShowInactive()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero)
        {
            Win32Native.ShowWindow(_hwnd, 4);
        }
    }

    public void FitMonitor(IntPtr referenceWindow)
    {
        const double panelWidth = 480;
        const double panelHeight = 360;
        if (!OperatingSystem.IsWindows() || referenceWindow == IntPtr.Zero)
        {
            Position = new PixelPoint(24, 24);
            Width = panelWidth;
            Height = panelHeight;
            return;
        }

        var rect = Win32Native.GetMonitorRectForWindow(referenceWindow);
        Position = new PixelPoint(rect.Left + 24, rect.Top + 24);
        Width = panelWidth;
        Height = panelHeight;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        if (TryGetPlatformHandle() is not { } platformHandle)
        {
            return;
        }

        _hwnd = platformHandle.Handle;
        Win32OverlayWindowHelper.ApplyBaseStyles(_hwnd);
        Win32OverlayWindowHelper.SetClickThrough(_hwnd, !_interactive);
    }
}