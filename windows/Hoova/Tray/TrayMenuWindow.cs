using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Tray;

/// <summary>
/// The menu of the icon, drawn by the app (the interface session's <see cref="TrayMenuView"/>), as on the Mac: the classic
/// menu of Windows has text only, and Microsoft documents no way to make it dark. It opens above the taskbar where the
/// icon was clicked, as a menu does, takes the keyboard, and closes on a click elsewhere, on Escape, or once a line is
/// chosen. It has the Acrylic, the rounded corners and the shadow of the menus of Windows 11. Created at the first
/// opening, then kept hidden. Interface thread only.
/// </summary>
internal sealed unsafe class TrayMenuWindow
{
    private readonly Window _window;
    private readonly TrayMenuView _view;
    private readonly HWND _hwnd;
    private DrawingPoint _anchor;
    private bool _keyboard;
    private bool _open;

    public TrayMenuWindow()
    {
        _view = new TrayMenuView();
        _view.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                Close();
            }
        };

        // The very first time, the menu can only be measured once it is on the screen.
        _view.Loaded += (_, _) =>
        {
            if (_open)
            {
                Place();
                if (_keyboard)
                {
                    _view.FocusFirstLine();
                }
            }
        };
        _window = new Window
        {
            Title = "Hoova",
            Content = _view,
            SystemBackdrop = new DesktopAcrylicBackdrop(),
        };
        _window.Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                Close(); // a click elsewhere, Alt+Tab, the Windows key: as a menu
            }
        };

        AppWindow appWindow = _window.AppWindow;
        appWindow.IsShownInSwitchers = false;
        OverlappedPresenter presenter = OverlappedPresenter.CreateForContextMenu();
        presenter.IsAlwaysOnTop = true;
        appWindow.SetPresenter(presenter);

        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id);
        var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        PInvoke.DwmSetWindowAttribute(
            _hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, (uint)sizeof(DWM_WINDOW_CORNER_PREFERENCE));
    }

    /// <summary>
    /// Opens the menu where the icon was clicked. The notification area gives Hoova the right to come in front.
    /// </summary>
    /// <param name="anchor">Where the icon was clicked, in physical pixels.</param>
    /// <param name="keyboard">Opened with the keyboard: the first line takes the focus.</param>
    public void Open(TrayMenuState state, ITrayMenuActions actions, DrawingPoint anchor, bool keyboard)
    {
        _anchor = anchor;
        _keyboard = keyboard;
        _open = true;
        _view.Show(state, new Closing(this, actions));
        Place();
        _window.Activate();
        PInvoke.SetForegroundWindow(_hwnd);
        if (keyboard && _view.XamlRoot is not null)
        {
            _view.FocusFirstLine();
        }
    }

    public void Close()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        _window.AppWindow.Hide();
    }

    /// <summary>The size the view asks for, and the place of a menu: above the taskbar, within the work area.</summary>
    private void Place()
    {
        HMONITOR monitor = PInvoke.MonitorFromPoint(_anchor, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        double scale = 1;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        var wanted = new Windows.Foundation.Size(240, 200); // not on the screen yet: measured again once loaded
        if (_view.XamlRoot is not null)
        {
            _view.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            wanted = _view.DesiredSize;
        }

        _window.AppWindow.ResizeClient(new SizeInt32(
            (int)Math.Ceiling(wanted.Width * scale), (int)Math.Ceiling(wanted.Height * scale)));
        SizeInt32 outer = _window.AppWindow.Size;
        var size = new SIZE { cx = outer.Width, cy = outer.Height };
        var flags = TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN
            | TRACK_POPUP_MENU_FLAGS.TPM_WORKAREA;
        if (PInvoke.CalculatePopupWindowPosition(in _anchor, in size, (uint)flags, null, out RECT result))
        {
            _window.AppWindow.Move(new PointInt32(result.left, result.top));
        }
        else
        {
            _window.AppWindow.Move(new PointInt32(_anchor.X, _anchor.Y - outer.Height));
        }
    }

    /// <summary>A line chosen: the menu closes first, then its action runs.</summary>
    private sealed class Closing(TrayMenuWindow menu, ITrayMenuActions actions) : ITrayMenuActions
    {
        public void FinishSetup() => Run(actions.FinishSetup);

        public void About() => Run(actions.About);

        public void Settings() => Run(actions.Settings);

        public void ReportProblem() => Run(actions.ReportProblem);

        public void Quit() => Run(actions.Quit);

        private void Run(Action action)
        {
            menu.Close();
            action();
        }
    }
}
