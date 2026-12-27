using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Overlay;

public partial class OverlayWindow : Window
{
    private bool _interactive;
    private IntPtr _hwnd;
    private DispatcherTimer? _styleTimer;

    public OverlayWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        Closed += OnClosed;
        LayoutUpdated += (_, _) => RefreshWin32ClickThrough();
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
            if (value)
            {
                StopStyleTimer();
            }
            else if (IsVisible)
            {
                StartStyleTimer();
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
            RefreshWin32ClickThrough();
            Win32Native.ShowWindow(_hwnd, 4);
            Dispatcher.UIThread.Post(RefreshWin32ClickThrough, DispatcherPriority.Render);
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
        StopStyleTimer();
        if (_hwnd != IntPtr.Zero && OperatingSystem.IsWindows())
        {
            Win32OverlayHitTestSubclass.Detach(_hwnd);
        }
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
        RefreshWin32ClickThrough();
        if (!_interactive)
        {
            StartStyleTimer();
        }
    }

    private void StartStyleTimer()
    {
        if (_styleTimer is not null || _interactive)
        {
            return;
        }

        _styleTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
        {
            RefreshWin32ClickThrough();
        });
        _styleTimer.Start();
    }

    private void StopStyleTimer()
    {
        if (_styleTimer is null)
        {
            return;
        }

        _styleTimer.Stop();
        _styleTimer = null;
    }

    private void EnsureClickThroughStyle()
    {
        if (!OperatingSystem.IsWindows() || _hwnd == IntPtr.Zero || _interactive)
        {
            return;
        }

        var style = (uint)Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GwlExstyle).ToInt64();
        if ((style & Win32Native.WsExTransparent) == 0)
        {
            Win32OverlayWindowHelper.SetClickThrough(_hwnd, clickThrough: true);
        }
    }

    internal void RefreshWin32ClickThrough()
    {
        if (!OperatingSystem.IsWindows() || _hwnd == IntPtr.Zero)
        {
            return;
        }

        Win32OverlayWindowHelper.SetClickThrough(_hwnd, !_interactive);
        EnsureClickThroughStyle();
    }
}