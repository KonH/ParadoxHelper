using Avalonia;
using Avalonia.Controls;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Overlay;

public partial class OverlayWindow : Window
{
    private bool _interactive;
    private IntPtr _hwnd;

    public OverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        InitializeNativeWindow();
        Opened += (_, _) => InitializeNativeWindow();
        Closed += OnClosed;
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
            RefreshWin32ClickThrough();
        }
    }

    public void SetContent(Control content) => HostContent.Content = content;

    public IntPtr GetWindowHandle() => _hwnd;

    internal void SetWindowHandleForTests(IntPtr hwnd) => _hwnd = hwnd;

    internal void SetInteractiveModeForTests(bool value)
    {
        _interactive = value;
        IsHitTestVisible = value;
    }

    public void ShowInactive()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero)
        {
            RefreshWin32ClickThrough();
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

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_hwnd != IntPtr.Zero && OperatingSystem.IsWindows())
        {
            Win32OverlayHitTestSubclass.Detach(_hwnd);
        }
    }

    private void InitializeNativeWindow()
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
        RefreshWin32ClickThrough();
    }

    internal void RefreshWin32ClickThrough()
    {
        if (!OperatingSystem.IsWindows() || _hwnd == IntPtr.Zero)
        {
            return;
        }

        Win32OverlayWindowHelper.SetClickThrough(_hwnd, !_interactive);
    }
}
