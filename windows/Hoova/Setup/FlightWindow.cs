using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hoova.Card;
using Hoova.Core;
using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Hoova.Setup;

/// <summary>
/// The flight at the end of the welcome, as on the Mac: Hoova leaves the page and joins its icon in the notification
/// area. A transparent window above everything, never activated, holds the interface session's <see cref="FlightView"/>
/// for the 0.8 s of the flight. Interface thread only.
/// </summary>
internal sealed unsafe class FlightWindow
{
    private const uint WM_MOUSEACTIVATE = 0x0021;
    private const nint MA_NOACTIVATE = 3;

    /// <summary>The size of the icon Hoova melts into, in effective pixels.</summary>
    private const double IconSide = 16;

    private readonly Window _window;
    private readonly FlightView _view;

    public FlightWindow()
    {
        _view = new FlightView();
        _window = new Window { Title = "Hoova", Content = _view, SystemBackdrop = new TransparentBackdrop() };
        AppWindow appWindow = _window.AppWindow;
        appWindow.IsShownInSwitchers = false;
        OverlappedPresenter presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsAlwaysOnTop = true;
        appWindow.SetPresenter(presenter);

        var hwnd = (HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id);
        nint style = PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= (nint)(WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW);
        PInvoke.SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style);
        PInvoke.SetWindowSubclass(hwnd, &SubclassProcedure, 1, 0);
        var corners = Windows.Win32.Graphics.Dwm.DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
        PInvoke.DwmSetWindowAttribute(
            hwnd, Windows.Win32.Graphics.Dwm.DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners,
            (uint)sizeof(Windows.Win32.Graphics.Dwm.DWM_WINDOW_CORNER_PREFERENCE));
        uint noColor = 0xFFFFFFFE; // DWMWA_COLOR_NONE
        PInvoke.DwmSetWindowAttribute(hwnd, Windows.Win32.Graphics.Dwm.DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noColor, sizeof(uint));
    }

    /// <summary>Hoova flies from where it is on the page to the icon, both on the screen in physical pixels.</summary>
    public void Fly(CaptureAnchor from, RECT to)
    {
        double scale = 1;
        HMONITOR monitor = PInvoke.MonitorFromPoint(
            new System.Drawing.Point((int)(from.X + (from.Width / 2)), (int)(from.Y + (from.Height / 2))),
            MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        // The points in effective pixels of the screen, then of the window that holds the flight.
        var start = new Windows.Foundation.Point((from.X + (from.Width / 2)) / scale, (from.Y + (from.Height / 2)) / scale);
        var end = new Windows.Foundation.Point((to.left + to.right) / 2.0 / scale, (to.top + to.bottom) / 2.0 / scale);
        double side = from.Width / scale;
        Windows.Foundation.Rect area = FlightView.Area(start, side, end);
        _window.AppWindow.MoveAndResize(new RectInt32(
            (int)Math.Round(area.X * scale), (int)Math.Round(area.Y * scale),
            (int)Math.Round(area.Width * scale), (int)Math.Round(area.Height * scale)));
        _window.AppWindow.Show(false);
        _view.Fly(
            new Windows.Foundation.Point(start.X - area.X, start.Y - area.Y), side,
            new Windows.Foundation.Point(end.X - area.X, end.Y - area.Y), IconSide,
            landed: () => _window.AppWindow.Hide());
    }

    /// <summary>
    /// Hoova flies from one card to the other (both in the final awakening), from the center of Hoova on the card the word
    /// comes from to its center on the new card, on the screen in physical pixels.
    /// </summary>
    public void FlyBetween(System.Drawing.Point from, System.Drawing.Point to)
    {
        double scale = 1;
        HMONITOR monitor = PInvoke.MonitorFromPoint(from, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        var start = new Windows.Foundation.Point(from.X / scale, from.Y / scale);
        var end = new Windows.Foundation.Point(to.X / scale, to.Y / scale);
        Windows.Foundation.Rect area = FlightView.AreaBetween(start, end, CardView.AuraSide);
        _window.AppWindow.MoveAndResize(new RectInt32(
            (int)Math.Round(area.X * scale), (int)Math.Round(area.Y * scale),
            (int)Math.Round(area.Width * scale), (int)Math.Round(area.Height * scale)));
        _window.AppWindow.Show(false);
        _view.FlyBetween(
            new Windows.Foundation.Point(start.X - area.X, start.Y - area.Y),
            new Windows.Foundation.Point(end.X - area.X, end.Y - area.Y),
            CardView.AuraSide,
            landed: () => _window.AppWindow.Hide());
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (message == WM_MOUSEACTIVATE)
        {
            return (LRESULT)MA_NOACTIVATE;
        }

        return PInvoke.DefSubclassProc(window, message, wParam, lParam);
    }
}
