using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace KeyTonesWin;

/// <summary>
/// Registers system-wide hotkeys with RegisterHotKey on a message-only window.
/// Using the system API (rather than the keyboard hook) means Windows reports
/// conflicts with other programs when a combination is already taken.
/// Must be created on a thread that pumps messages (the WPF UI thread).
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _source;
    private readonly HashSet<int> _registered = new();
    private bool _disposed;

    public IntPtr Handle { get; }

    /// <summary>Raised with the hotkey id when its combination is pressed.</summary>
    public event Action<int>? Pressed;

    public HotkeyManager()
    {
        var parameters = new HwndSourceParameters("KeyTonesHotkeys")
        {
            ParentWindow = HWND_MESSAGE,
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        Handle = _source.Handle;
    }

    /// <summary>
    /// Register (or replace) the hotkey with this id. False for an invalid
    /// setting or when Windows refuses because the combination is taken.
    /// </summary>
    public bool Register(int id, HotkeySetting hotkey)
    {
        if (_disposed) return false;
        Unregister(id);
        if (hotkey == null || !hotkey.IsValid) return false;

        if (!RegisterHotKey(Handle, id, (uint)hotkey.Modifiers | MOD_NOREPEAT, (uint)hotkey.Key))
            return false;
        _registered.Add(id);
        return true;
    }

    public void Unregister(int id)
    {
        if (!_registered.Remove(id)) return;
        try { UnregisterHotKey(Handle, id); } catch { }
    }

    public bool IsRegistered(int id) => _registered.Contains(id);

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = (int)wParam;
            if (_registered.Contains(id))
            {
                handled = true;
                Pressed?.Invoke(id);
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            foreach (var id in _registered.ToArray()) Unregister(id);
            _source.RemoveHook(WndProc);
            _source.Dispose();
        }
        catch
        {
            // Shutting down; nothing useful to do about a failed cleanup.
        }
        _disposed = true;
    }
}
