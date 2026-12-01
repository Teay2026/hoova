using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Hoova.Tray;

/// <summary>
/// Hoova's icon in the notification area; a click opens Hoova's menu (<see cref="TrayMenuWindow"/>). WinUI has none: this
/// is the Windows API itself (Shell_NotifyIcon). A hidden window receives the icon's clicks, and the changes of theme. Like StatusIcon.swift on the
/// Mac, the icon is Hoova awake; reading while it explains, its eyes going back and forth; asleep when the model has left
/// memory; or with a little moon that fills while the model is prepared. It is of one color, drawn by the interface
/// session for a light and for a dark taskbar, and follows the taskbar's theme. Create and use it on the interface thread.
/// </summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint WM_APP = 0x8000;
    private const uint NIN_SELECT = 0x0400;
    private const uint NIN_KEYSELECT = 0x0401;
    private const uint NOTIFYICON_VERSION_4 = 4;

    private const uint CallbackMessage = WM_APP + 1;

    /// <summary>
    /// Where Windows keeps the theme of the taskbar, the Start menu and the notification area: 1 for light, 0 for dark,
    /// as PowerToys reads it (LightSwitch, ThemeHelper.cpp).
    /// </summary>
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static TrayIcon? s_current;
    private static uint s_taskbarCreated;

    private readonly string _tooltip;
    private readonly Action<System.Drawing.Point, bool> _openMenu;
    private readonly HWND _window;
    private readonly DispatcherQueueTimer _reading;
    private readonly Dictionary<string, HICON> _icons = [];
    private HICON _shown;
    private bool _lightTaskbar;
    private bool _working;
    private bool _asleep;
    private double? _preparing;
    private int _step;

    /// <param name="tooltip">Shown when the pointer rests on the icon.</param>
    /// <param name="openMenu">
    /// Opens Hoova's menu: where the icon was clicked, in physical pixels, and whether it was with the keyboard.
    /// </param>
    public TrayIcon(string tooltip, Action<System.Drawing.Point, bool> openMenu)
    {
        if (Interlocked.CompareExchange(ref s_current, this, null) is not null)
        {
            throw new InvalidOperationException("Only one notification icon can exist.");
        }

        _tooltip = tooltip;
        _openMenu = openMenu;
        _lightTaskbar = LightTaskbar();

        // While Hoova reads and writes, its eyes go from one side to the other, every 0.45 s.
        _reading = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _reading.Interval = TimeSpan.FromSeconds(0.45);
        _reading.Tick += (_, _) =>
        {
            _step++;
            Show();
        };

        s_taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
        _window = CreateHiddenWindow();
        _shown = Icon(Look());
        Add();
    }

    /// <summary>Hoova reads or writes an explanation, even with its card closed.</summary>
    public bool Working
    {
        get => _working;
        set
        {
            if (_working == value)
            {
                return;
            }

            _working = value;
            _step = 0;
            if (value)
            {
                _reading.Start();
            }
            else
            {
                _reading.Stop();
            }

            Show();
        }
    }

    /// <summary>The model has left memory: Hoova sleeps until the next gesture.</summary>
    public bool Asleep
    {
        get => _asleep;
        set
        {
            _asleep = value;
            Show();
        }
    }

    /// <summary>The preparation of the model, from 0 to 1: a little moon fills. Null when nothing is being prepared.</summary>
    public double? Preparing
    {
        get => _preparing;
        set
        {
            _preparing = value;
            Show();
        }
    }

    /// <summary>
    /// Where the icon is on the screen, in physical pixels: Hoova flies there at the end of the welcome. Null when Windows
    /// cannot tell (the icon hidden under ^, for instance).
    /// </summary>
    public RECT? IconRect()
    {
        var identifier = new NOTIFYICONIDENTIFIER { cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER), hWnd = _window, uID = 1 };
        return PInvoke.Shell_NotifyIconGetRect(in identifier, out RECT rect).Succeeded && rect.right > rect.left ? rect : null;
    }

    public void Dispose()
    {
        _reading.Stop();
        NOTIFYICONDATAW data = NewData(0);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, data);
        ForgetIcons();
        PInvoke.DestroyWindow(_window);
        Interlocked.CompareExchange(ref s_current, null, this);
    }

    /// <summary>The icon's file for the current state, as StatusIcon.update() chooses it on the Mac.</summary>
    private string Look()
    {
        if (_preparing is { } preparing)
        {
            return $"Preparing{(int)Math.Round(Math.Clamp(preparing, 0, 1) * 10)}";
        }

        if (_working)
        {
            return _step % 2 == 0 ? "Reading0" : "Reading1";
        }

        return _asleep ? "Asleep" : "Awake";
    }

    private void Show()
    {
        HICON icon = Icon(Look());
        if (icon == _shown)
        {
            return;
        }

        _shown = icon;
        NOTIFYICONDATAW data = NewData(NOTIFY_ICON_DATA_FLAGS.NIF_ICON);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, data);
    }

    /// <summary>
    /// The icon of a state, for the taskbar's theme, at the size of the notification area. Until the interface session's
    /// icons are in the package, the app's provisional icon.
    /// </summary>
    private HICON Icon(string look)
    {
        string theme = _lightTaskbar ? "Light" : "Dark";
        string key = $"{theme}/{look}";
        if (_icons.TryGetValue(key, out HICON icon))
        {
            return icon;
        }

        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Tray", theme, look + ".ico");
        if (!File.Exists(path))
        {
            path = App.IconPath;
        }

        icon = LoadIcon(path);
        _icons[key] = icon;
        return icon;
    }

    private void ForgetIcons()
    {
        foreach (HICON icon in _icons.Values)
        {
            if (icon.Value is not null)
            {
                PInvoke.DestroyIcon(icon);
            }
        }

        _icons.Clear();
    }

    /// <summary>The taskbar changed theme: the icon follows, in its other color.</summary>
    private void ThemeChanged()
    {
        bool light = LightTaskbar();
        if (light == _lightTaskbar)
        {
            return;
        }

        _lightTaskbar = light;
        HICON old = _shown;
        Dictionary<string, HICON> oldIcons = new(_icons);
        _icons.Clear();
        _shown = default;
        Show();

        // The old icons go once the notification area shows the new one.
        foreach (HICON icon in oldIcons.Values)
        {
            if (icon.Value is not null && icon != old)
            {
                PInvoke.DestroyIcon(icon);
            }
        }

        if (old.Value is not null)
        {
            PInvoke.DestroyIcon(old);
        }
    }

    private static bool LightTaskbar()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false; // a dark taskbar, as Windows has by default when it says nothing
        }
    }

    private void Add()
    {
        NOTIFYICONDATAW data = NewData(
            NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON
            | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP);
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, data))
        {
            Debug.WriteLine("Notification icon: could not be added.");
            return;
        }

        data.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, data);
    }

    private NOTIFYICONDATAW NewData(NOTIFY_ICON_DATA_FLAGS flags)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _window,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = CallbackMessage,
            hIcon = _shown,
        };
        var tip = new Span<char>(&data.szTip, 128);
        int length = Math.Min(_tooltip.Length, tip.Length - 1);
        _tooltip.AsSpan(0, length).CopyTo(tip);
        tip[length] = '\0';
        return data;
    }

    /// <summary>A hidden window, not a message-only one: only top-level windows hear the change of theme.</summary>
    private static HWND CreateHiddenWindow()
    {
        fixed (char* className = "HoovaNotifyIcon")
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
                0, className, className, 0, 0, 0, 0, 0, default(HWND), default(HMENU), windowClass.hInstance, null);
            if (window.Value is null)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return window;
        }
    }

    private static HICON LoadIcon(string path)
    {
        int size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        fixed (char* file = path)
        {
            HANDLE image = PInvoke.LoadImage(
                default(HINSTANCE), file, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_LOADFROMFILE);
            return new HICON(image.Value);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (s_current is { } tray)
            {
                if (message == CallbackMessage)
                {
                    // Version 4: the event is in the low word of lParam, the pointer in wParam.
                    uint notification = (uint)(lParam.Value & 0xFFFF);
                    if (notification is WM_CONTEXTMENU or NIN_SELECT or NIN_KEYSELECT)
                    {
                        // A click, left or right, opens the menu, as on the Mac; so does Enter on the icon.
                        int x = (short)(wParam.Value & 0xFFFF);
                        int y = (short)((wParam.Value >> 16) & 0xFFFF);
                        tray._openMenu(new System.Drawing.Point(x, y), notification == NIN_KEYSELECT);
                    }

                    return default;
                }

                if (message == s_taskbarCreated)
                {
                    tray.Add(); // Explorer restarted: put the icon back
                    return default;
                }

                // Windows says the theme changed with this setting's name.
                if (message == WM_SETTINGCHANGE && lParam.Value != 0
                    && new string((char*)lParam.Value) == "ImmersiveColorSet")
                {
                    tray.ThemeChanged();
                }

            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Notification icon: {e}"); // never let an exception cross into Windows
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
