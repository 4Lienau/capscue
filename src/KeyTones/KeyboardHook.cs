using System.Runtime.InteropServices;

namespace KeyTonesWin;

public enum KeyGroup
{
    Lowercase,
    Uppercase,
    Space,
    Modifier,
    Other,
}

public enum CapsLockMode
{
    Normal,   // key behaves as usual
    Disabled, // key does nothing
    Shift,    // key acts as a Shift key while held
}

/// <summary>
/// Global low-level keyboard hook. Classifies each physical key press into a
/// KeyGroup and raises events. Must be installed on a thread that pumps
/// messages (the WPF UI thread). The keystroke itself is never stored,
/// logged, or forwarded anywhere — it is classified and discarded.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const uint LLKHF_INJECTED = 0x10;

    private const int VK_SHIFT = 0x10;
    private const int VK_CAPITAL = 0x14;
    private const int VK_SPACE = 0x20;

    private static readonly HashSet<int> ModifierVks = new()
    {
        0x10, 0xA0, 0xA1, // Shift
        0x11, 0xA2, 0xA3, // Ctrl
        0x12, 0xA4, 0xA5, // Alt
        0x5B, 0x5C,       // Win
        0x14,             // Caps Lock
    };

    private const int TripleTapWindowMs = 600;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const byte CAPS_SCANCODE = 0x3A;
    private const int VK_LSHIFT = 0xA0;
    private const byte LSHIFT_SCANCODE = 0x2A;

    /// <summary>
    /// If Caps Lock is currently toggled on, injects a synthetic press to turn
    /// it off. Injected events carry LLKHF_INJECTED, so they bypass both the
    /// block and the sound handling above.
    /// </summary>
    public static void ClearCapsLockState()
    {
        if ((GetKeyState(VK_CAPITAL) & 1) == 0) return;
        keybd_event((byte)VK_CAPITAL, CAPS_SCANCODE, 0, UIntPtr.Zero);
        keybd_event((byte)VK_CAPITAL, CAPS_SCANCODE, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private readonly LowLevelKeyboardProc _proc;
    private IntPtr _hookId = IntPtr.Zero;
    private readonly HashSet<int> _heldKeys = new();

    private int _tapCount;
    private uint _lastTapTime;

    private TripleTapModifier _tripleTapKey = TripleTapModifier.Ctrl;

    // Replaced as a whole (never mutated) because the hook callback reads it.
    private volatile HotkeySetting[] _suppressed = Array.Empty<HotkeySetting>();

    public event Action<KeyGroup>? KeyPressed;
    public event Action? TripleTapDetected;

    public bool TripleTapEnabled { get; set; } = true;

    /// <summary>Which modifier the triple-tap uses. Left and right variants both count.</summary>
    public TripleTapModifier TripleTapKey
    {
        get => _tripleTapKey;
        set
        {
            _tripleTapKey = value;
            _tapCount = 0;
        }
    }

    /// <summary>
    /// Hotkey combinations that must not play a key sound. The key event is
    /// still passed on; only KeyPressed is skipped for the completing key-down.
    /// </summary>
    public void SetSuppressedHotkeys(IEnumerable<HotkeySetting> hotkeys)
    {
        _suppressed = hotkeys.Where(h => h.IsValid)
            .Select(h => new HotkeySetting { Modifiers = h.Modifiers, Key = h.Key })
            .ToArray();
    }

    /// <summary>How the physical Caps Lock key behaves (normal / disabled / shift).</summary>
    public CapsLockMode CapsLockBehavior { get; set; } = CapsLockMode.Normal;

    private bool _capsHeldAsShift;

    public KeyboardHook()
    {
        _proc = HookCallback;
    }

    public void Install()
    {
        if (_hookId != IntPtr.Zero) return;
        _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hookId == IntPtr.Zero)
            throw new InvalidOperationException(
                $"Failed to install keyboard hook (error {Marshal.GetLastWin32Error()}).");
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = (int)wParam;
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            var vk = (int)info.vkCode;
            bool injected = (info.flags & LLKHF_INJECTED) != 0;

            if (!injected)
            {
                // Physical Caps Lock is swallowed in Disabled and Shift modes.
                // In Shift mode a synthetic Shift press is held for as long as
                // the physical key is held, so the OS (and every app) sees a
                // real Shift. Injected events — including our own — bypass this.
                if (vk == VK_CAPITAL && CapsLockBehavior != CapsLockMode.Normal)
                {
                    if (CapsLockBehavior == CapsLockMode.Shift)
                    {
                        if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                        {
                            if (!_capsHeldAsShift)
                            {
                                _capsHeldAsShift = true;
                                keybd_event((byte)VK_LSHIFT, LSHIFT_SCANCODE, 0, UIntPtr.Zero);
                                KeyPressed?.Invoke(KeyGroup.Modifier);
                            }
                        }
                        else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                        {
                            _capsHeldAsShift = false;
                            keybd_event((byte)VK_LSHIFT, LSHIFT_SCANCODE, KEYEVENTF_KEYUP, UIntPtr.Zero);
                        }
                    }
                    return (IntPtr)1;
                }

                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                {
                    bool isRepeat = !_heldKeys.Add(vk);
                    bool isModifier = ModifierVks.Contains(vk);

                    // Holding a modifier auto-repeats WM_KEYDOWN; only sound the initial press.
                    if ((!isModifier || !isRepeat) && !(!isModifier && CompletesSuppressedHotkey(vk)))
                    {
                        KeyPressed?.Invoke(Classify(vk));
                    }

                    if (!isRepeat)
                        TrackTripleTap(vk, info.time);
                }
                else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                {
                    _heldKeys.Remove(vk);
                }
            }
        }
        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private bool CompletesSuppressedHotkey(int vk)
    {
        var list = _suppressed;
        if (list.Length == 0) return false;

        var held = HotkeyModifiers.None;
        if (IsDown(0x12)) held |= HotkeyModifiers.Alt;
        if (IsDown(0x11)) held |= HotkeyModifiers.Ctrl;
        if (IsDown(VK_SHIFT)) held |= HotkeyModifiers.Shift;
        if (IsDown(0x5B) || IsDown(0x5C)) held |= HotkeyModifiers.Win;

        foreach (var h in list)
            if (h.Key == vk && h.Modifiers == held) return true;
        return false;
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private bool IsTripleTapKey(int vk) => _tripleTapKey switch
    {
        TripleTapModifier.Shift => vk is 0xA0 or 0xA1,
        TripleTapModifier.Alt => vk is 0xA4 or 0xA5,
        _ => vk is 0xA2 or 0xA3,
    };

    private static KeyGroup Classify(int vk)
    {
        if (vk is >= 0x41 and <= 0x5A) // A–Z
        {
            bool shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
            bool caps = (GetKeyState(VK_CAPITAL) & 1) != 0;
            return shift ^ caps ? KeyGroup.Uppercase : KeyGroup.Lowercase;
        }
        if (vk == VK_SPACE) return KeyGroup.Space;
        if (ModifierVks.Contains(vk)) return KeyGroup.Modifier;
        return KeyGroup.Other;
    }

    private void TrackTripleTap(int vk, uint time)
    {
        if (!TripleTapEnabled) return;

        if (!IsTripleTapKey(vk))
        {
            _tapCount = 0;
            return;
        }

        _tapCount = time - _lastTapTime <= TripleTapWindowMs ? _tapCount + 1 : 1;
        _lastTapTime = time;

        if (_tapCount >= 3)
        {
            _tapCount = 0;
            TripleTapDetected?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_capsHeldAsShift)
        {
            _capsHeldAsShift = false;
            keybd_event((byte)VK_LSHIFT, LSHIFT_SCANCODE, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }
}
