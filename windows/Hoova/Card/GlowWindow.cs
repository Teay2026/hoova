using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hoova.Core;
using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Hoova.Card;

/// <summary>
/// At the double Ctrl, the word read lights up a moment on the screen (Glow.swift on the Mac): the interface session's
/// <see cref="GlowView"/>, in a transparent window above everything, never activated, over the word grown by
/// <see cref="GlowView.Room"/> on every side, hidden after <see cref="GlowView.Duration"/>. Created once. Interface thread.
/// </summary>
internal sealed unsafe class GlowWindow
{
    private const uint WM_MOUSEACTIVATE = 0x0021;
    private const nint MA_NOACTIVATE = 3;

    private readonly Window _window;
    private readonly GlowView _view;
    private readonly HWND _hwnd;
    private readonly DispatcherQueueTimer _hide;

    public GlowWindow()
    {
        _view = new GlowView();
        _window = new Window { Title = "Hoova", Content = _view, SystemBackdrop = new TransparentBackdrop() };
        AppWindow appWindow = _window.AppWindow;
        appWindow.IsShownInSwitchers = false;
        OverlappedPresenter presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsAlwaysOnTop = true;
        appWindow.SetPresenter(presenter);

        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id);
        nint style = PInvoke.GetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= (nint)(WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW);
        PInvoke.SetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style);
        PInvoke.SetWindowSubclass(_hwnd, &SubclassProcedure, 1, 0);
        var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
        PInvoke.DwmSetWindowAttribute(
            _hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, (uint)sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        uint noColor = 0xFFFFFFFE; // DWMWA_COLOR_NONE
        PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noColor, sizeof(uint));

        _hide = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hide.Interval = TimeSpan.FromSeconds(GlowView.Duration);
        _hide.IsRepeating = false;
        _hide.Tick += (_, _) => _window.AppWindow.Hide();
    }

    /// <summary>Lights up the word, whose frame is on the screen in physical pixels.</summary>
    public void Show(CaptureAnchor word)
    {
        double scale = 1;
        HMONITOR monitor = PInvoke.MonitorFromPoint(
            new System.Drawing.Point((int)(word.X + (word.Width / 2)), (int)(word.Y + (word.Height / 2))),
            MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        double room = GlowView.Room * scale;
        _window.AppWindow.MoveAndResize(new RectInt32(
            (int)Math.Round(word.X - room), (int)Math.Round(word.Y - room),
            (int)Math.Round(word.Width + (2 * room)), (int)Math.Round(word.Height + (2 * room))));
        _window.AppWindow.Show(false);
        PInvoke.SetWindowPos(
            _hwnd, (HWND)new IntPtr(-1), 0, 0, 0, 0, // HWND_TOPMOST
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        _view.Show(new Windows.Foundation.Rect(GlowView.Room, GlowView.Room, word.Width / scale, word.Height / scale));
        _hide.Stop();
        _hide.Start();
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
