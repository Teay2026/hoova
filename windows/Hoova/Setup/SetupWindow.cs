using Hoova.Core;
using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Setup;

/// <summary>
/// The welcome window, at the first launch (SetupWindow.swift on the Mac): the interface session's
/// <see cref="SetupView"/>, « une nuit, une lune ». The view draws the sky up to the top, under the title bar, as on the
/// Mac. Closing it leaves the welcome where it was: « Finish setup… » in the menu opens it again. Interface thread only.
/// </summary>
internal sealed class SetupWindow
{
    private readonly Window _window;
    private readonly SetupView _view;
    private readonly HWND _hwnd;
    private bool _placed;

    public SetupWindow()
    {
        _view = new SetupView();
        _window = new Window { Title = "Hoova", Content = _view, ExtendsContentIntoTitleBar = true };
        AppWindow appWindow = _window.AppWindow;
        appWindow.SetIcon(App.IconPath);
        appWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        appWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
        }

        appWindow.Closing += (window, e) =>
        {
            e.Cancel = true; // kept: the welcome resumes where it was
            window.Hide();
            IsOpen = false;
        };
        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(appWindow.Id);
    }

    public bool IsOpen { get; private set; }

    /// <summary>Whether the welcome window is the one in front: the gesture made there is its own.</summary>
    public bool IsInFront => IsOpen && PInvoke.GetForegroundWindow() == _hwnd;

    /// <summary>The real card of the trial is open: Hoova leaves the page meanwhile, then comes back with a hop.</summary>
    public bool CardOpen
    {
        set => _view.CardOpen = value;
    }

    public void Show(SetupState state, ISetupActions actions)
    {
        _view.Show(state, actions);
        if (!_placed)
        {
            _placed = true;
            double scale = PInvoke.GetDpiForWindow(_hwnd) / 96.0;
            Windows.Foundation.Size size = SetupView.WindowSize; // the client area, title bar included
            _window.AppWindow.ResizeClient(new SizeInt32((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale)));
            DisplayArea display = DisplayArea.GetFromWindowId(_window.AppWindow.Id, DisplayAreaFallback.Primary);
            RectInt32 work = display.WorkArea;
            SizeInt32 outer = _window.AppWindow.Size;
            _window.AppWindow.Move(new PointInt32(work.X + ((work.Width - outer.Width) / 2), work.Y + ((work.Height - outer.Height) / 2)));
        }

        IsOpen = true;
        _window.Activate();
    }

    public void Update(SetupState state)
    {
        if (IsOpen)
        {
            _view.Update(state);
        }
    }

    public void Close()
    {
        IsOpen = false;
        _window.AppWindow.Hide();
    }

    /// <summary>
    /// The word of the sample sentence under the pointer, for the trial, with its frame on the screen; null elsewhere.
    /// </summary>
    public Capture? CaptureAt(DrawingPoint pointer)
    {
        if (!IsOpen || _view.XamlRoot is null || _view.CaptureAt(ToView(pointer)) is not { } capture)
        {
            return null;
        }

        // The view gives the word's frame in its own effective pixels: on the screen, it is in physical pixels.
        return capture.Anchor is { } frame
            ? capture with { Anchor = ToScreen(new Windows.Foundation.Rect(frame.X, frame.Y, frame.Width, frame.Height)) }
            : capture;
    }

    /// <summary>Where Hoova is on the screen, in physical pixels: the flight of the end starts there.</summary>
    public CaptureAnchor? HoovaOnScreen() => _view.HoovaBounds is { } bounds ? ToScreen(bounds) : null;

    private Windows.Foundation.Point ToView(DrawingPoint pointer)
    {
        var client = new System.Drawing.Point(pointer.X, pointer.Y);
        PInvoke.ScreenToClient(_hwnd, ref client);
        double scale = _view.XamlRoot!.RasterizationScale;
        Windows.Foundation.Point origin = _view.TransformToVisual(null).TransformPoint(default);
        return new Windows.Foundation.Point((client.X / scale) - origin.X, (client.Y / scale) - origin.Y);
    }

    private CaptureAnchor ToScreen(Windows.Foundation.Rect rect)
    {
        var client = new System.Drawing.Point(0, 0);
        PInvoke.ClientToScreen(_hwnd, ref client);
        double scale = _view.XamlRoot?.RasterizationScale ?? 1;
        Windows.Foundation.Point origin = _view.TransformToVisual(null).TransformPoint(default);
        return new CaptureAnchor(
            client.X + ((origin.X + rect.X) * scale), client.Y + ((origin.Y + rect.Y) * scale), rect.Width * scale, rect.Height * scale);
    }
}
