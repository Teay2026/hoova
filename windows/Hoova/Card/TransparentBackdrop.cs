using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Hoova.Card;

/// <summary>
/// A backdrop that lets the desktop show through the window: around the card, where the mascot stands, the window draws
/// nothing. A system backdrop is a brush of the system compositor (Windows.UI.Composition), which needs a dispatcher
/// queue of the system on the interface thread: WinUI's own queue does not count. The window under the content must
/// let the desktop through too (<see cref="SeeThrough"/>).
/// </summary>
internal sealed unsafe partial class TransparentBackdrop : SystemBackdrop
{
    private const int ThreadCurrent = 2; // DQTYPE_THREAD_CURRENT
    private const int ComSta = 2; // DQTAT_COM_STA
    private const uint WM_ERASEBKGND = 0x0014;
    private const uint WM_NCCALCSIZE = 0x0083;
    private const nuint SubclassId = 7;

    /// <summary>The system's dispatcher queue of the interface thread, kept for the life of the app.</summary>
    private static nint s_queueController;
    private static Windows.UI.Composition.Compositor? s_compositor;

    private Windows.UI.Composition.CompositionColorBrush? _brush;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        _brush = Compositor().CreateColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
        connectedTarget.SystemBackdrop = _brush;
        SeeThrough(xamlRoot);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        disconnectedTarget.SystemBackdrop = null;
        _brush?.Dispose();
        _brush = null;
    }

    /// <summary>
    /// The window that holds the content paints its own background, white, its class's color, under the transparent
    /// content: around the card, Hoova's place showed white (29 November). Its frame now covers all of it, and its
    /// background is painted black, which the frame shows as transparent. And it keeps no thin frame of Windows around the
    /// content: that frame narrowed the card's view by 2 points on each side (356 instead of 360), so the card no longer fit
    /// its place, and XAML clipped it to that place, with Hoova above it (30 November).
    /// </summary>
    private static void SeeThrough(XamlRoot xamlRoot)
    {
        var window = (HWND)Win32Interop.GetWindowFromWindowId(xamlRoot.ContentIslandEnvironment.AppWindowId);
        if (window.Value is null)
        {
            return;
        }

        var everywhere = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        PInvoke.DwmExtendFrameIntoClientArea(window, &everywhere);
        PInvoke.SetWindowSubclass(window, &Borderless, SubclassId, 0);
        PInvoke.SetWindowPos(
            window, default, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        PInvoke.InvalidateRect(window, (RECT*)null, true);
    }

    /// <summary>The whole window is its content, with nothing painted behind it.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT Borderless(HWND window, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (message == WM_NCCALCSIZE && wParam.Value != 0)
        {
            return (LRESULT)0; // no frame: the client area is the whole window
        }

        if (message == WM_ERASEBKGND)
        {
            PInvoke.GetClientRect(window, out RECT client);
            PInvoke.FillRect(new HDC((void*)wParam.Value), &client, new HBRUSH(PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.BLACK_BRUSH).Value));
            return (LRESULT)1;
        }

        return PInvoke.DefSubclassProc(window, message, wParam, lParam);
    }

    private static Windows.UI.Composition.Compositor Compositor()
    {
        if (s_compositor is null)
        {
            if (Windows.System.DispatcherQueue.GetForCurrentThread() is null && s_queueController == 0)
            {
                var options = new DispatcherQueueOptions
                {
                    Size = Marshal.SizeOf<DispatcherQueueOptions>(),
                    ThreadType = ThreadCurrent,
                    ApartmentType = ComSta,
                };
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out s_queueController));
            }

            s_compositor = new Windows.UI.Composition.Compositor();
        }

        return s_compositor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int Size;
        public int ThreadType;
        public int ApartmentType;
    }

    [LibraryImport("CoreMessaging.dll")]
    private static partial int CreateDispatcherQueueController(DispatcherQueueOptions options, out nint dispatcherQueueController);
}
