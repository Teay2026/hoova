using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace Hoova.Settings;

/// <summary>
/// The settings window: a window of Windows, with the interface session's <see cref="SettingsView"/> on Mica, like the
/// Settings of Windows 11. One at a time; closing it hides it, and the next opening shows it again. Each setting counts
/// at once (SettingsWindow.swift on the Mac). Interface thread only.
/// </summary>
internal sealed class SettingsWindow
{
    // The size of the window, in effective pixels, as the interface session drew it: its content scrolls when the screen
    // is shorter.
    private const int Width = 560;
    private const int Height = 720;

    private readonly Window _window;
    private readonly SettingsView _view;
    private bool _placed;

    public SettingsWindow()
    {
        _view = new SettingsView();
        _window = new Window
        {
            Title = AppText.SettingsTitle,
            Content = _view,
            SystemBackdrop = new MicaBackdrop(),
        };
        AppWindow appWindow = _window.AppWindow;
        appWindow.SetIcon(App.IconPath);
        appWindow.Closing += (window, e) =>
        {
            e.Cancel = true; // kept for the next opening
            window.Hide();
            IsOpen = false;
        };
    }

    public bool IsOpen { get; private set; }

    /// <summary>Opens the window, in front, centered on the screen the first time.</summary>
    public void Show(SettingsState state, ISettingsActions actions)
    {
        _view.Show(state, actions);
        if (!_placed)
        {
            _placed = true;
            DisplayArea display = DisplayArea.GetFromWindowId(_window.AppWindow.Id, DisplayAreaFallback.Primary);
            double scale = (double)Windows.Win32.PInvoke.GetDpiForWindow(
                (Windows.Win32.Foundation.HWND)Win32Interop.GetWindowFromWindowId(_window.AppWindow.Id)) / 96;
            var size = new SizeInt32((int)(Width * scale), (int)(Height * scale));
            RectInt32 work = display.WorkArea;
            _window.AppWindow.MoveAndResize(new RectInt32(
                work.X + ((work.Width - size.Width) / 2), work.Y + ((work.Height - size.Height) / 2), size.Width, size.Height));
        }

        IsOpen = true;
        _window.Activate();
    }

    /// <summary>A setting changed, or a download moved: the open window shows it.</summary>
    public void Update(SettingsState state)
    {
        if (IsOpen)
        {
            _view.Update(state);
        }
    }
}
