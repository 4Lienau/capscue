using System.Runtime.InteropServices;
using System.Text;

namespace KeyTonesWin;

/// <summary>
/// Identifies the app that owns the foreground window. It reads only that process's
/// executable path: nothing about window titles or content is looked at.
/// </summary>
public sealed class ForegroundAppTracker
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private IntPtr _lastHwnd;
    private uint _lastPid;
    private AppEntry? _lastEntry;

    /// <summary>The most recent foreground app that was not this process.</summary>
    public AppEntry? LastOther { get; private set; }

    /// <summary>The foreground app, or null if it cannot be determined.</summary>
    public AppEntry? Current()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            _lastHwnd = IntPtr.Zero;
            _lastPid = 0;
            _lastEntry = null;
            return null;
        }

        GetWindowThreadProcessId(hwnd, out uint pid);

        // Called on every keystroke: skip opening a process handle when nothing changed.
        if (hwnd == _lastHwnd && pid == _lastPid)
            return _lastEntry;

        AppEntry? entry = null;
        var path = pid == 0 ? null : TryGetProcessPath((int)pid);
        if (!string.IsNullOrEmpty(path))
            entry = new AppEntry { Exe = System.IO.Path.GetFileName(path), Path = path };

        _lastHwnd = hwnd;
        _lastPid = pid;
        _lastEntry = entry;

        if (entry != null && pid != (uint)Environment.ProcessId)
            LastOther = entry;
        return entry;
    }

    public static string? TryGetProcessPath(int pid)
    {
        try
        {
            var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var buffer = new StringBuilder(1024);
                uint size = (uint)buffer.Capacity;
                return QueryFullProcessImageNameW(handle, 0, buffer, ref size) ? buffer.ToString() : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>True when the foreground window seen by the last Current() call belongs to this process.</summary>
    internal bool IsSelf => _lastPid == (uint)Environment.ProcessId;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref uint size);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
