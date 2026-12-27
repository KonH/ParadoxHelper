using Avalonia.Controls;
using Avalonia.Threading;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Overlay;

public sealed class OverlayController : IDisposable
{
    public const string DefaultVisibilityHotkey = "Ctrl+Shift+O";
    public const string DefaultInteractiveHotkey = "Ctrl+Shift+I";
    public const string UnavailableMessage = "Overlay unavailable on this OS.";

    private readonly IForegroundWindowSource _foregroundSource;
    private System.Threading.Timer? _foregroundTimer;
    private GlobalHotkeyHost? _hotkeyHost;
    private OverlayWindow? _window;
    private Control? _content;
    private string _targetProcessName = "eu5";
    private string _visibilityHotkey = DefaultVisibilityHotkey;
    private string _interactiveHotkey = DefaultInteractiveHotkey;
    private bool _userWantsVisible;
    private bool _running;
    private bool _registerHotkeys = true;
    private bool _smokeRelaxedForeground;
    private string? _error;

    public OverlayController()
        : this(OperatingSystem.IsWindows() ? new Win32ForegroundWindowSource() : new NullForegroundWindowSource())
    {
    }

    internal OverlayController(IForegroundWindowSource foregroundSource, bool registerHotkeys = true)
    {
        _registerHotkeys = registerHotkeys;
        _foregroundSource = foregroundSource;
    }

    public bool IsAvailable => OperatingSystem.IsWindows();

    public bool IsRunning => _running;

    public bool UserWantsVisible => _userWantsVisible;

    public bool IsInteractive => _window?.InteractiveMode ?? false;

    public bool IsEffectivelyVisible => _window?.IsVisible ?? false;

    public string? Error => _error;

    internal bool SmokeRelaxedForeground
    {
        get => _smokeRelaxedForeground;
        set => _smokeRelaxedForeground = value;
    }

    public string TargetProcessName => _targetProcessName;

    public string VisibilityHotkey => _visibilityHotkey;

    public string InteractiveHotkey => _interactiveHotkey;

    public string? Start(string targetProcessName, Control content)
    {
        if (!IsAvailable)
        {
            _error = UnavailableMessage;
            return _error;
        }

        Stop();
        _error = null;
        _targetProcessName = string.IsNullOrWhiteSpace(targetProcessName) ? "eu5" : targetProcessName.Trim();
        _content = content;
        _userWantsVisible = true;

        _window = new OverlayWindow();
        _window.SetContent(content);

        var validationError = ValidateHotkeyStrings();
        if (validationError != null)
        {
            _error = validationError;
            Stop();
            return validationError;
        }

        var hotkeyError = RegisterHotkeys();
        if (hotkeyError != null)
        {
            _error = hotkeyError;
            Stop();
            return hotkeyError;
        }

        _running = true;
        _foregroundTimer = new System.Threading.Timer(
            _ => Dispatcher.UIThread.Post(UpdateForegroundVisibility),
            null,
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(500));
        UpdateForegroundVisibility();
        return null;
    }

    public void Stop()
    {
        _foregroundTimer?.Dispose();
        _foregroundTimer = null;
        _hotkeyHost?.Dispose();
        _hotkeyHost = null;

        if (_window != null)
        {
            _window.Close();
            _window = null;
        }

        _running = false;
        _userWantsVisible = false;
        _content = null;
    }

    public string? ConfigureHotkeys(string? visibilityHotkey, string? interactiveHotkey)
    {
        if (!IsAvailable)
        {
            _error = UnavailableMessage;
            return _error;
        }

        _visibilityHotkey = string.IsNullOrWhiteSpace(visibilityHotkey) ? DefaultVisibilityHotkey : visibilityHotkey.Trim();
        _interactiveHotkey = string.IsNullOrWhiteSpace(interactiveHotkey)
            ? DefaultInteractiveHotkey
            : interactiveHotkey.Trim();

        var validationError = ValidateHotkeyStrings();
        if (validationError != null)
        {
            _error = validationError;
            return validationError;
        }

        if (!_running)
        {
            _error = null;
            return null;
        }

        _hotkeyHost?.Dispose();
        _hotkeyHost = null;
        return RegisterHotkeys();
    }

    public void ToggleVisibility()
    {
        if (!_running)
        {
            return;
        }

        _userWantsVisible = !_userWantsVisible;
        UpdateForegroundVisibility();
    }

    public void ToggleInteractive()
    {
        if (!_running || _window == null)
        {
            return;
        }

        _window.InteractiveMode = !_window.InteractiveMode;
        UpdateForegroundVisibility();
    }

    public void Dispose() => Stop();

    internal void UpdateForegroundVisibility()
    {
        if (!_running || _window == null)
        {
            return;
        }

        if (!_userWantsVisible)
        {
            if (_window.IsVisible)
            {
                _window.Hide();
            }

            return;
        }

        var foreground = _foregroundSource.GetForeground();
        var overlayHwnd = _window.GetWindowHandle();
        var shouldShow = _smokeRelaxedForeground
            ? _userWantsVisible && IsTargetProcessRunning()
            : ForegroundMatcher.ShouldShowOverlay(
                foreground,
                _targetProcessName,
                overlayHwnd,
                _window.InteractiveMode);

        if (shouldShow)
        {
            var referenceWindow = _smokeRelaxedForeground
                ? FindTargetMainWindowHandle()
                : foreground.WindowHandle;
            _window.FitMonitor(referenceWindow);
            if (!_window.IsVisible)
            {
                _window.ShowInactive();
            }
        }
        else if (_window.IsVisible)
        {
            _window.Hide();
        }
    }

    private string? ValidateHotkeyStrings()
    {
        var visibility = HotkeyParser.TryParse(_visibilityHotkey);
        if (!visibility.Success)
        {
            return visibility.Error;
        }

        var interactive = HotkeyParser.TryParse(_interactiveHotkey);
        if (!interactive.Success)
        {
            return interactive.Error;
        }

        return null;
    }

    private IntPtr FindTargetMainWindowHandle()
    {
        var normalized = ForegroundMatcher.NormalizeProcessName(_targetProcessName);
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            try
            {
                if (ForegroundMatcher.ProcessNameMatches(process.ProcessName, normalized)
                    && process.MainWindowHandle != IntPtr.Zero)
                {
                    return process.MainWindowHandle;
                }
            }
            finally
            {
                process.Dispose();
            }
        }

        return IntPtr.Zero;
    }

    private bool IsTargetProcessRunning()
    {
        var normalized = ForegroundMatcher.NormalizeProcessName(_targetProcessName);
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            try
            {
                if (ForegroundMatcher.ProcessNameMatches(process.ProcessName, normalized))
                {
                    return true;
                }
            }
            finally
            {
                process.Dispose();
            }
        }

        return false;
    }

    private string? RegisterHotkeys()
    {
        if (!_registerHotkeys)
        {
            return null;
        }

        var visibility = HotkeyParser.TryParse(_visibilityHotkey);
        if (!visibility.Success)
        {
            _error = visibility.Error;
            return visibility.Error;
        }

        var interactive = HotkeyParser.TryParse(_interactiveHotkey);
        if (!interactive.Success)
        {
            _error = interactive.Error;
            return interactive.Error;
        }

        try
        {
            _hotkeyHost = GlobalHotkeyHost.Create(action => Dispatcher.UIThread.Post(action));
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            return ex.Message;
        }

        var reg1 = _hotkeyHost.TryRegister(visibility.Modifiers, visibility.VirtualKey, ToggleVisibility);
        if (reg1 != null)
        {
            _error = reg1;
            return reg1;
        }

        var reg2 = _hotkeyHost.TryRegister(interactive.Modifiers, interactive.VirtualKey, ToggleInteractive);
        if (reg2 != null)
        {
            _error = reg2;
            return reg2;
        }

        return null;
    }

    private sealed class NullForegroundWindowSource : IForegroundWindowSource
    {
        public ForegroundInfo GetForeground() => new(IntPtr.Zero, null);
    }
}