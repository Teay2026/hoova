using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Hoova.Gesture;

/// <summary>
/// Watches the keyboard and the mouse everywhere in Windows through raw input (RIDEV_INPUTSINK), on a thread of
/// its own, so that a busy interface never delays the gesture. Keys typed by software (Hoova's own Ctrl+C,
/// remote-control tools) come from no device and are ignored. Events are raised on the watcher's thread.
/// </summary>
internal sealed unsafe class RawInputWatcher : IDisposable
{
    private const uint WM_INPUT = 0x00FF;
    private const uint WM_QUIT = 0x0012;
    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_APP = 0x8000;
    private const uint SetShortcutMessage = WM_APP + 1;

    /// <summary>
    /// Development builds only: a message that stands for the gesture, at the pointer, for the engine session's own tests
    /// (Windows ignores keys sent by software: Hoova cannot be tested with a double Ctrl sent by a program).
    /// </summary>
    private const uint TestGestureMessage = WM_APP + 2;

    /// <summary>Development builds only: a message that stands for a first Ctrl, at the pointer, for the same tests.</summary>
    private const uint TestFirstTapMessage = WM_APP + 3;
    private const int ShortcutId = 1;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint RIM_TYPEMOUSE = 0;
    private const uint RIM_TYPEKEYBOARD = 1;
    private const ushort RI_KEY_BREAK = 0x01;
    private const ushort RI_KEY_E0 = 0x02;
    private const ushort RI_KEY_E1 = 0x04;
    private const ushort KEYBOARD_OVERRUN_MAKE_CODE = 0xFF;
    private const ushort RightShiftMakeCode = 0x36;

    // Mouse buttons pressed: left, right, middle, 4, 5. Then the vertical and horizontal wheels.
    private const ushort ButtonsDown = 0x0001 | 0x0004 | 0x0010 | 0x0040 | 0x0100;
    private const ushort LeftDown = 0x0001;
    private const ushort LeftUp = 0x0002;
    private const ushort Wheels = 0x0400 | 0x0800;
    private const int MOUSE_MOVE_ABSOLUTE = 0x01;

    private const ushort VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const ushort VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
    private const ushort VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_FAKE = 0xFF;

    private static readonly HWND HwndMessage = (HWND)new IntPtr(-3);
    private static RawInputWatcher? s_current;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private uint _threadId;
    private Exception? _startError;

    public RawInputWatcher()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Hoova input" };
    }

    /// <summary>
    /// A key, whether it is the right one of a pair (right Ctrl, right Shift…), its virtual-key code, and pressed (true)
    /// or released (false).
    /// </summary>
    public event Action<GestureKey, bool, ushort, bool>? Key;

    /// <summary>The classic shortcut chosen in the settings was pressed.</summary>
    public event Action? Shortcut;

#if DEBUG
    /// <summary>Development builds only: the test message came, standing for the gesture.</summary>
    public event Action? TestGesture;

    /// <summary>Development builds only: the test message came, standing for a first Ctrl.</summary>
    public event Action? TestFirstTap;
#endif

    /// <summary>A mouse button pressed, anywhere.</summary>
    public event Action? Click;

    /// <summary>The left mouse button pressed (true) or released (false): selections are made with it.</summary>
    public event Action<bool>? LeftButton;

    /// <summary>A scroll, vertical or horizontal.</summary>
    public event Action? Wheel;

    /// <summary>The pointer moved.</summary>
    public event Action? MouseMove;

    /// <summary>
    /// The watcher's own window, on a thread that always handles its messages: the clipboard needs such a window
    /// as its owner while Hoova copies a selection.
    /// </summary>
    public HWND Window { get; private set; }

    public void Start()
    {
        if (Interlocked.CompareExchange(ref s_current, this, null) is not null)
        {
            throw new InvalidOperationException("Only one raw input watcher can run.");
        }

        _thread.Start();
        _started.Wait();
        if (_startError is not null)
        {
            throw new InvalidOperationException("The keyboard and mouse watcher could not start.", _startError);
        }
    }

    /// <summary>Whether a modifier, on one side, is down now, as Windows sees it. Any thread.</summary>
    public static bool IsKeyDown(GestureKey key, bool right)
    {
        ushort virtualKey = key switch
        {
            GestureKey.Control => right ? VK_RCONTROL : VK_LCONTROL,
            GestureKey.Shift => right ? VK_RSHIFT : VK_LSHIFT,
            GestureKey.Alt => right ? VK_RMENU : VK_LMENU,
            GestureKey.Windows => right ? VK_RWIN : VK_LWIN,
            _ => 0,
        };
        return virtualKey != 0 && (PInvoke.GetAsyncKeyState(virtualKey) & 0x8000) != 0;
    }

    /// <summary>
    /// Sets the classic shortcut, or removes it (null). False when Windows refuses it: another app has it already.
    /// The watcher's thread registers it, as Windows wants: it is the thread that receives it.
    /// </summary>
    public bool SetShortcut(Shortcut? shortcut)
    {
        nuint packed = shortcut is { } chosen ? ((nuint)chosen.Modifiers << 16) | chosen.Key : 0;
        return PInvoke.SendMessage(Window, SetShortcutMessage, packed, 0).Value != 0;
    }

    public void Dispose()
    {
        if (_threadId != 0)
        {
            PInvoke.PostThreadMessage(_threadId, WM_QUIT, 0, 0);
        }

        Interlocked.CompareExchange(ref s_current, null, this);
    }

    private void Run()
    {
        try
        {
            _threadId = PInvoke.GetCurrentThreadId();
            HWND window = CreateMessageWindow();
            Window = window;

            RAWINPUTDEVICE* devices = stackalloc RAWINPUTDEVICE[2];
            devices[0] = new RAWINPUTDEVICE // keyboard
            {
                usUsagePage = 0x01,
                usUsage = 0x06,
                dwFlags = RAWINPUTDEVICE_FLAGS.RIDEV_INPUTSINK,
                hwndTarget = window,
            };
            devices[1] = new RAWINPUTDEVICE // mouse
            {
                usUsagePage = 0x01,
                usUsage = 0x02,
                dwFlags = RAWINPUTDEVICE_FLAGS.RIDEV_INPUTSINK,
                hwndTarget = window,
            };
            if (!PInvoke.RegisterRawInputDevices(devices, 2, (uint)sizeof(RAWINPUTDEVICE)))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        catch (Exception e)
        {
            _startError = e;
            _started.Set();
            return;
        }

        _started.Set();

        MSG message;
        while ((int)PInvoke.GetMessage(&message, default, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(message);
            PInvoke.DispatchMessage(message);
        }
    }

    private static HWND CreateMessageWindow()
    {
        fixed (char* className = "HoovaRawInput")
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WindowProcedure,
                hInstance = PInvoke.GetModuleHandle(default(PCWSTR)),
                lpszClassName = className,
            };
            if (PInvoke.RegisterClassEx(&windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            HWND window = PInvoke.CreateWindowEx(
                0, className, default(PCWSTR), 0, 0, 0, 0, 0, HwndMessage, default(HMENU), windowClass.hInstance, null);
            if (window.Value is null)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return window;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            switch (message)
            {
                case WM_INPUT:
                    s_current?.OnRawInput(new HRAWINPUT((void*)lParam.Value));
                    break;
                case WM_HOTKEY when (int)wParam.Value == ShortcutId:
                    s_current?.Shortcut?.Invoke();
                    return default;
#if DEBUG
                case TestGestureMessage:
                    s_current?.TestGesture?.Invoke();
                    return default;
                case TestFirstTapMessage:
                    s_current?.TestFirstTap?.Invoke();
                    return default;
#endif
                case SetShortcutMessage:
                    PInvoke.UnregisterHotKey(window, ShortcutId);
                    if (wParam.Value == 0)
                    {
                        return (LRESULT)1;
                    }

                    uint modifiers = (uint)(wParam.Value >> 16) | MOD_NOREPEAT;
                    return (LRESULT)(PInvoke.RegisterHotKey(window, ShortcutId, (HOT_KEY_MODIFIERS)modifiers, (uint)(wParam.Value & 0xFFFF)) ? 1 : 0);
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Raw input: {e}"); // never let an exception cross into Windows
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    private void OnRawInput(HRAWINPUT handle)
    {
        Span<byte> buffer = stackalloc byte[sizeof(RAWINPUT)];
        uint size = (uint)buffer.Length;
        uint read = PInvoke.GetRawInputData(
            handle, RAW_INPUT_DATA_COMMAND_FLAGS.RID_INPUT, buffer, ref size, (uint)sizeof(RAWINPUTHEADER));
        if (read == uint.MaxValue || read < (uint)sizeof(RAWINPUTHEADER))
        {
            return;
        }

        ref readonly RAWINPUT input = ref MemoryMarshal.AsRef<RAWINPUT>(buffer);
        if (input.header.dwType == RIM_TYPEKEYBOARD)
        {
            // Keys typed by software have no device: Hoova's own Ctrl+C must count neither as the gesture
            // nor as the key that closes the card.
            if (input.header.hDevice.Value is not null)
            {
                OnKeyboard(input.data.keyboard);
            }
        }
        else if (input.header.dwType == RIM_TYPEMOUSE)
        {
            OnMouse(input.data.mouse);
        }
    }

    private void OnKeyboard(in RAWKEYBOARD keyboard)
    {
        if (keyboard.MakeCode == KEYBOARD_OVERRUN_MAKE_CODE || keyboard.VKey == VK_FAKE)
        {
            return;
        }

        GestureKey key = keyboard.VKey switch
        {
            // The Pause key sends a fake Ctrl, marked E1: not a real Ctrl.
            VK_CONTROL or VK_LCONTROL or VK_RCONTROL when (keyboard.Flags & RI_KEY_E1) == 0 => GestureKey.Control,
            VK_SHIFT or VK_LSHIFT or VK_RSHIFT => GestureKey.Shift,
            VK_MENU or VK_LMENU or VK_RMENU => GestureKey.Alt,
            VK_LWIN or VK_RWIN => GestureKey.Windows,
            _ => GestureKey.Other,
        };

        // Raw input says "Ctrl" for both: the right one is marked E0; the right Shift has its own scan code.
        bool right = key switch
        {
            GestureKey.Control or GestureKey.Alt => (keyboard.Flags & RI_KEY_E0) != 0,
            GestureKey.Shift => keyboard.MakeCode == RightShiftMakeCode,
            GestureKey.Windows => keyboard.VKey == VK_RWIN,
            _ => false,
        };
        Key?.Invoke(key, right, keyboard.VKey, (keyboard.Flags & RI_KEY_BREAK) == 0);
    }

    private void OnMouse(in RAWMOUSE mouse)
    {
        ushort buttons = mouse.Anonymous.Anonymous.usButtonFlags;
        if ((buttons & LeftDown) != 0)
        {
            LeftButton?.Invoke(true);
        }

        if ((buttons & ButtonsDown) != 0)
        {
            Click?.Invoke();
        }

        if ((buttons & LeftUp) != 0)
        {
            LeftButton?.Invoke(false);
        }

        if ((buttons & Wheels) != 0)
        {
            Wheel?.Invoke();
        }

        if (mouse.lLastX != 0 || mouse.lLastY != 0 || ((int)mouse.usFlags & MOUSE_MOVE_ABSOLUTE) != 0)
        {
            MouseMove?.Invoke();
        }
    }
}
