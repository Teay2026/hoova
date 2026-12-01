using System.Diagnostics;
using System.Reflection;
using Hoova.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;

namespace Hoova.About;

/// <summary>
/// « À propos de Hoova » (AboutPanel in StatusMenu.swift): the interface session's <see cref="AboutView"/>, on Mica,
/// under the usual title bar of Windows. Windows has no standard about panel, so the full licenses, which macOS shows
/// inside the app, are one text file of the package, opened by a link. One window, hidden when closed.
/// Interface thread only.
/// </summary>
internal sealed class AboutWindow
{
    private readonly Window _window;
    private readonly AboutView _view;
    private bool _placed;

    public AboutWindow()
    {
        _view = new AboutView();
        _window = new Window { Title = AboutText.Title, Content = _view, SystemBackdrop = new MicaBackdrop() };
        AppWindow appWindow = _window.AppWindow;
        appWindow.SetIcon(App.IconPath);
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        appWindow.Closing += (window, e) =>
        {
            e.Cancel = true; // kept for the next opening
            window.Hide();
        };
    }

    public void Show()
    {
        _view.Show(Version(), Copyright(), () => _ = OpenLicensesAsync());
        if (!_placed)
        {
            _placed = true;
            var hwnd = (Windows.Win32.Foundation.HWND)Win32Interop.GetWindowFromWindowId(_window.AppWindow.Id);
            double scale = Windows.Win32.PInvoke.GetDpiForWindow(hwnd) / 96.0;
            Windows.Foundation.Size size = AboutView.WindowSize;
            _window.AppWindow.ResizeClient(new SizeInt32((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale)));
            RectInt32 work = DisplayArea.GetFromWindowId(_window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            SizeInt32 outer = _window.AppWindow.Size;
            _window.AppWindow.Move(new PointInt32(work.X + ((work.Width - outer.Width) / 2), work.Y + ((work.Height - outer.Height) / 2)));
        }

        _window.Activate();
    }

    /// <summary>The version of the package, in three numbers, as the Mac shows it (« 0.1.0 »).</summary>
    private static string Version()
    {
        PackageVersion version = Package.Current.Id.Version;
        return $"{version.Major}.{version.Minor}.{version.Build}";
    }

    private static string Copyright() =>
        typeof(AboutWindow).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";

    /// <summary>The full licenses, in the text editor of Windows.</summary>
    private static async Task OpenLicensesAsync()
    {
        try
        {
            StorageFile file = await StorageFile.GetFileFromApplicationUriAsync(new Uri("ms-appx:///Licenses.txt"));
            await Launcher.LaunchFileAsync(file);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Licenses: {e.GetType().Name}");
        }
    }
}
