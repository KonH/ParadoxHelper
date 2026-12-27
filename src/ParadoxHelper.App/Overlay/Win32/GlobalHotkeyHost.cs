using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace ParadoxHelper.App.Overlay.Win32;

internal sealed class GlobalHotkeyHost : IDisposable
{
    private static readonly ConcurrentDictionary<IntPtr, GlobalHotkeyHost> Instances = new();
    private static readonly WndProcDelegate WndProcStatic = StaticWndProc;
    private static readonly IntPtr WndProcPointer = Marshal.GetFunctionPointerForDelegate(WndProcStatic);
    private static readonly object Gate = new();
    private static bool _classRegistered;

    private readonly Action<Action> _marshalToUi;
    private readonly Dictionary<int, Action> _handlers = new();
    private IntPtr _hwnd;
    private int _nextId;
    private bool _disposed;

    private GlobalHotkeyHost(Action<Action> marshalToUi)
    {
        _marshalToUi = marshalToUi;
        if (Dispatcher.UIThread.CheckAccess())
        {
            CreateMessageWindow();
        }
        else
        {
            Dispatcher.UIThread.Invoke(CreateMessageWindow);
        }

        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"Failed to create hotkey message window (Win32 error {Marshal.GetLastWin32Error()}).");
        }
    }

    public static GlobalHotkeyHost Create(Action<Action> marshalToUi) => new(marshalToUi);

    public string? TryRegister(uint modifiers, uint virtualKey, Action handler)
    {
        var id = Interlocked.Increment(ref _nextId);
        if (!Win32Native.RegisterHotKey(_hwnd, id, modifiers, virtualKey))
        {
            return $"RegisterHotKey failed (Win32 error {Marshal.GetLastWin32Error()}).";
        }

        _handlers[id] = handler;
        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        void DisposeCore()
        {
            foreach (var id in _handlers.Keys)
            {
                Win32Native.UnregisterHotKey(_hwnd, id);
            }

            _handlers.Clear();
            if (_hwnd != IntPtr.Zero)
            {
                Instances.TryRemove(_hwnd, out _);
                Win32Native.DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            DisposeCore();
        }
        else
        {
            Dispatcher.UIThread.Invoke(DisposeCore);
        }
    }

    private void CreateMessageWindow()
    {
        EnsureWindowClass();
        _hwnd = Win32Native.CreateWindowEx(
            0,
            HotkeyWindowClassName,
            null,
            0,
            0,
            0,
            0,
            0,
            Win32Native.HwndMessage,
            IntPtr.Zero,
            Win32Native.GetModuleHandle(null),
            IntPtr.Zero);
        if (_hwnd != IntPtr.Zero)
        {
            Instances[_hwnd] = this;
        }
    }

    private static void EnsureWindowClass()
    {
        lock (Gate)
        {
            if (_classRegistered)
            {
                return;
            }

            var hInstance = Win32Native.GetModuleHandle(null);
            var wc = new Win32Native.WndclassEx
            {
                Size = (uint)Marshal.SizeOf<Win32Native.WndclassEx>(),
                WndProc = WndProcPointer,
                Instance = hInstance,
                ClassName = HotkeyWindowClassName,
            };
            var atom = Win32Native.RegisterClassEx(ref wc);
            if (atom == 0)
            {
                var error = Marshal.GetLastWin32Error();
                if (error != 1410)
                {
                    throw new InvalidOperationException($"RegisterClassEx failed (Win32 error {error}).");
                }
            }

            _classRegistered = true;
        }
    }

    private static IntPtr StaticWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Win32Native.WmHotkey
            && Instances.TryGetValue(hwnd, out var host))
        {
            var id = wParam.ToInt32();
            if (host._handlers.TryGetValue(id, out var handler))
            {
                host._marshalToUi(handler);
            }

            return IntPtr.Zero;
        }

        return Win32Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private const string HotkeyWindowClassName = "ParadoxHelper.HotkeyHost";

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}