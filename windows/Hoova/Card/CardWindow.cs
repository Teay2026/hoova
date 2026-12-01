using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hoova.Core;
using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Card;

/// <summary>
/// The window of the card: created once at launch, it opens at the pointer and never takes the keyboard. It stays above
/// everything, out of the taskbar and Alt+Tab, and a click on it never activates it. It shows the interface session's
/// <see cref="CardView"/>: the card, and the transparent room around it where Hoova stands. Clicks in that room go
/// through to the window below; only the card and the mascot take them. It also keeps the streak of explanations that
/// wakes Hoova up, as Popup.swift does on the Mac.
/// Show, update and hide on the interface thread; the other members are safe from the input thread.
/// </summary>
internal sealed unsafe class CardWindow
{
    // Sizes in effective pixels, scaled to the screen under the pointer.
    private const double CardWidth = 340;
    private const double OffsetX = 12;
    private const double OffsetY = 20;

    /// <summary>The tallest card: below the pointer when it fits there, otherwise above it.</summary>
    private const double TallestCard = 320;

    /// <summary>Above the card, the place of the mascot that takes clicks: around its seat, 16 from the right edge.</summary>
    private const double MascotZoneWidth = 80;
    private const double SeatCenterFromRight = 30;

    /// <summary>The pointer farther than this from where the card opened, and not on it, closes the card.</summary>
    private const double CloseDistance = 260;

    private const uint WM_MOUSEACTIVATE = 0x0021;
    private const nint MA_NOACTIVATE = 3;

    private readonly Window _window;
    private readonly CardView _view;
    private readonly HWND _hwnd;
    private Placement? _placement;

    public CardWindow()
    {
        _view = new CardView();
        _view.Loaded += (_, _) =>
        {
            // The very first time, the card can only be measured once it is on the screen.
            if (Volatile.Read(ref _placement) is { } placement)
            {
                Fit(placement);
            }
        };
        _window = new Window
        {
            Title = "Hoova",
            Content = _view,
            SystemBackdrop = new TransparentBackdrop(),
        };

        AppWindow appWindow = _window.AppWindow;
        appWindow.IsShownInSwitchers = false; // out of the taskbar and Alt+Tab
        OverlappedPresenter presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMinimizable = false;
        presenter.IsMaximizable = false;
        presenter.IsAlwaysOnTop = true;
        appWindow.SetPresenter(presenter);

        // Never activated: not when shown, not when clicked.
        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id);
        nint style = PInvoke.GetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= (nint)(WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW);
        PInvoke.SetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style);
        PInvoke.SetWindowSubclass(_hwnd, &SubclassProcedure, 1, 0);

        // No frame of Windows 11 around the transparent window: no rounded corners, no border line.
        var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
        PInvoke.DwmSetWindowAttribute(
            _hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, (uint)sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        uint noColor = 0xFFFFFFFE; // DWMWA_COLOR_NONE
        PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noColor, sizeof(uint));
    }

    /// <summary>Whether the card is open. Safe from any thread.</summary>
    public bool IsOpen => Volatile.Read(ref _placement) is not null;

    /// <summary>The gesture, as the messages of the card say it (« Réessaie avec Ctrl Ctrl. »). Interface thread.</summary>
    public string Gesture
    {
        set => _view.Gesture = value;
    }

    /// <summary>Hoova's level on this card, in the streak of explanations.</summary>
    public int Level => _view.Level;

    /// <summary>
    /// Opens the card under the pointer, or under a word given on the screen (the word of the other card, for Hoova on
    /// Hoova), without taking the keyboard: below when the tallest card fits there, otherwise above. In front of the other
    /// card. Interface thread.
    /// </summary>
    public void Show(CardContent content, CardLook look, CaptureAnchor? under = null)
    {
        long start = Stopwatch.GetTimestamp();
        PInvoke.GetCursorPos(out DrawingPoint pointer);
        if (under is { } word)
        {
            pointer = new DrawingPoint((int)Math.Round(word.X), (int)Math.Round(word.Y + word.Height));
        }

        HMONITOR monitor = PInvoke.MonitorFromPoint(pointer, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        double scale = 1;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, ref info);
        RECT work = info.rcWork;

        // Under a word, the card's left edge is the word's, just below it: as if the pointer were at its bottom left.
        if (under is { } below)
        {
            pointer = new DrawingPoint(
                (int)Math.Round(below.X) - Pixels(OffsetX, scale), (int)Math.Round(below.Y + below.Height) - Pixels(OffsetY - 4, scale));
        }

        _view.Level = look.Level;
        _view.Awakening = look.Awakening;
        _view.Nested = look.Nested;
        _view.Flying = look.Flying;
        _view.Open(content);
        Thickness room = _view.Room;

        // The card's left edge 12 to the right of the pointer, slid left to stay on the screen; the window holds the
        // transparent room around it.
        int cardX = pointer.X + Pixels(OffsetX, scale);
        int cardWidth = Pixels(CardWidth, scale);
        if (cardX + cardWidth > work.right)
        {
            cardX = Math.Max(work.left, work.right - cardWidth);
        }

        bool above = pointer.Y + Pixels(OffsetY + TallestCard, scale) > work.bottom;
        var placement = new Placement(pointer, default, default, default, CloseDistance * scale, scale, above, work, room);
        placement = placement.WithHeight(cardX - Pixels(room.Left, scale), Pixels(Measure(), scale));
        Apply(placement);
        Volatile.Write(ref _placement, placement);
        LookAt(pointer);
        _window.AppWindow.Show(false);

        // In front of the other card, still without being activated.
        PInvoke.SetWindowPos(
            _hwnd, (HWND)new IntPtr(-1), 0, 0, 0, 0, // HWND_TOPMOST
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Debug.WriteLine($"Card shown in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms, level {_view.Level}");
    }

    /// <summary>
    /// For a double Ctrl on this card (Hoova on Hoova): the selection, or the word, under a point of the screen, with its
    /// frame on the screen in physical pixels. Null elsewhere on the card. Interface thread.
    /// </summary>
    public Capture? CaptureAt(DrawingPoint pointer)
    {
        if (Volatile.Read(ref _placement) is not { } placement)
        {
            return null;
        }

        double scale = placement.Scale;
        var point = new Windows.Foundation.Point(
            (pointer.X - placement.Window.X) / scale, (pointer.Y - placement.Window.Y) / scale);
        if (_view.CaptureAt(point) is not { } capture)
        {
            return null;
        }

        return capture.Anchor is { } word
            ? capture with
            {
                Anchor = new CaptureAnchor(
                    placement.Window.X + (word.X * scale), placement.Window.Y + (word.Y * scale), word.Width * scale, word.Height * scale),
            }
            : capture;
    }

    /// <summary>Hoova leaves this card for the other one: it slips behind, or it flies. Interface thread.</summary>
    public void SendMascotAway(bool flight) => _view.SendMascotAway(flight);

    /// <summary>The center of Hoova on the screen, in physical pixels; null when the card is closed.</summary>
    public DrawingPoint? MascotOnScreen()
    {
        if (Volatile.Read(ref _placement) is not { } placement)
        {
            return null;
        }

        Windows.Foundation.Point center = _view.MascotCenter;
        return new DrawingPoint(
            placement.Window.X + (int)Math.Round(center.X * placement.Scale), placement.Window.Y + (int)Math.Round(center.Y * placement.Scale));
    }

    /// <summary>Shows new content in the open card, which keeps its place and fits its height. Interface thread.</summary>
    public void Update(CardContent content)
    {
        if (Volatile.Read(ref _placement) is not { } placement)
        {
            return; // hidden: the next card starts afresh
        }

        _view.Update(content);
        Fit(placement);
    }

    /// <summary>Where the pointer is on the screen: Hoova's eyes follow it while the card is open. Interface thread.</summary>
    public void LookAt(DrawingPoint pointer)
    {
        if (Volatile.Read(ref _placement) is { } placement)
        {
            RectInt32 window = placement.Window;
            _view.LookAt(new Windows.Foundation.Point(
                (pointer.X - window.X) / placement.Scale, (pointer.Y - window.Y) / placement.Scale));
        }
    }

    /// <summary>
    /// Marks the card as closing and returns true when it was open, so that a burst of events asks only once
    /// for <see cref="Hide"/>. Safe from any thread.
    /// </summary>
    public bool BeginHide() => Interlocked.Exchange(ref _placement, null) is not null;

    /// <summary>Hides the card, and stops what moves on it until the next one. Interface thread.</summary>
    public void Hide()
    {
        Volatile.Write(ref _placement, null);
        _view.Close();
        _window.AppWindow.Hide();
    }

    /// <summary>Whether a point is on the open card or on the mascot. Safe from any thread.</summary>
    public bool Contains(DrawingPoint point) => Volatile.Read(ref _placement) is { } placement && placement.Contains(point);

    /// <summary>
    /// Whether the pointer went too far from where the card opened, without being on it. Safe from any thread.
    /// </summary>
    public bool IsTooFar(DrawingPoint point) => Volatile.Read(ref _placement) is { } placement && placement.IsTooFar(point);

    private static int Pixels(double effective, double scale) => (int)Math.Round(effective * scale);

    /// <summary>The height of the view with its room, in effective pixels.</summary>
    private double Measure()
    {
        Thickness room = _view.Room;
        if (_view.XamlRoot is null)
        {
            return room.Top + 120 + room.Bottom; // not on the screen yet: measured again once loaded
        }

        _view.Measure(new Windows.Foundation.Size(CardWidth + room.Left + room.Right, double.PositiveInfinity));
        return _view.DesiredSize.Height;
    }

    /// <summary>Gives the open card the height of its content, growing away from the pointer.</summary>
    private void Fit(Placement placement)
    {
        Placement fitted = placement.WithHeight(placement.Window.X, Pixels(Measure(), placement.Scale));
        if (fitted.Window == placement.Window)
        {
            return;
        }

        Apply(fitted);
        Interlocked.CompareExchange(ref _placement, fitted, placement); // unless closed meanwhile
    }

    /// <summary>Moves the window, and lets clicks through everywhere but on the card and the mascot.</summary>
    private void Apply(Placement placement)
    {
        RectInt32 window = placement.Window;
        _window.AppWindow.MoveAndResize(window);
        HRGN card = PInvoke.CreateRectRgn(
            placement.Card.X - window.X, placement.Card.Y - window.Y,
            placement.Card.X - window.X + placement.Card.Width, placement.Card.Y - window.Y + placement.Card.Height);
        HRGN mascot = PInvoke.CreateRectRgn(
            placement.Mascot.X - window.X, placement.Mascot.Y - window.Y,
            placement.Mascot.X - window.X + placement.Mascot.Width, placement.Mascot.Y - window.Y + placement.Mascot.Height);
        PInvoke.CombineRgn(card, card, mascot, RGN_COMBINE_MODE.RGN_OR);
        PInvoke.DeleteObject(mascot);
        if (PInvoke.SetWindowRgn(_hwnd, card, true) == 0)
        {
            PInvoke.DeleteObject(card); // otherwise Windows owns it
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProcedure(
        HWND window, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (message == WM_MOUSEACTIVATE)
        {
            return (LRESULT)MA_NOACTIVATE; // a click never activates the card
        }

        return PInvoke.DefSubclassProc(window, message, wParam, lParam);
    }

    /// <summary>
    /// Where the card opened: the pointer, the window, the card and the mascot's zone on the screen, and the side of
    /// the pointer the card grows on.
    /// </summary>
    private sealed record Placement(
        DrawingPoint Anchor, RectInt32 Window, RectInt32 Card, RectInt32 Mascot, double CloseDistance, double Scale,
        bool Above, RECT Work, Thickness Room)
    {
        /// <summary>
        /// The placement for a height of the view: below the pointer, or above it with the card's bottom kept in place.
        /// </summary>
        public Placement WithHeight(int x, int height)
        {
            int top = Pixels(Room.Top, Scale);
            int cardHeight = Math.Max(1, height - top - Pixels(Room.Bottom, Scale));
            int offset = Pixels(OffsetY, Scale);
            int cardY = Above ? Math.Max(Work.top, Anchor.Y - offset - cardHeight) : Anchor.Y + offset;
            var card = new RectInt32(x + Pixels(Room.Left, Scale), cardY, Pixels(CardWidth, Scale), cardHeight);
            int zoneWidth = Pixels(MascotZoneWidth, Scale);
            int zoneX = card.X + card.Width - Pixels(SeatCenterFromRight, Scale) - (zoneWidth / 2);
            var mascot = new RectInt32(zoneX, cardY - top, zoneWidth, top);
            return this with
            {
                Window = new RectInt32(x, cardY - top, Pixels(CardWidth + Room.Left + Room.Right, Scale), height),
                Card = card,
                Mascot = mascot,
            };
        }

        public bool Contains(DrawingPoint point) => Inside(Card, point) || Inside(Mascot, point);

        public bool IsTooFar(DrawingPoint point)
        {
            if (Contains(point))
            {
                return false;
            }

            double dx = point.X - Anchor.X;
            double dy = point.Y - Anchor.Y;
            return (dx * dx) + (dy * dy) > CloseDistance * CloseDistance;
        }

        private static bool Inside(RectInt32 rect, DrawingPoint point) =>
            point.X >= rect.X && point.X < rect.X + rect.Width && point.Y >= rect.Y && point.Y < rect.Y + rect.Height;
    }
}
