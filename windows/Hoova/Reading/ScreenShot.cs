using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Reading;

/// <summary>
/// A capture of the screen around the pointer, taken once at the gesture, before the card shows: every reading
/// on the screen of this explanation uses it, so the card never hides the text it reads. GDI (BitBlt) needs no
/// permission on Windows. The zone is the Mac's (ScreenOCRReader.zone): 700 effective pixels left and right of
/// the pointer, 500 above and below, within the window under the pointer.
/// </summary>
internal sealed unsafe class ScreenShot
{
    private const double HalfWidth = 700;
    private const double HalfHeight = 500;

    /// <summary>Effective pixels around the pointer that must differ for the area to hold anything to read.</summary>
    private const double BlankBox = 60;

    private ScreenShot(byte[] pixels, int left, int top, int width, int height, double scale, DrawingPoint pointer)
    {
        Pixels = pixels;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        Scale = scale;
        Pointer = pointer;
    }

    /// <summary>The pixels, blue, green, red then an unused byte, row after row from the top.</summary>
    public byte[] Pixels { get; }

    /// <summary>Where the capture starts on the screen, in physical pixels.</summary>
    public int Left { get; }

    public int Top { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Physical pixels per effective pixel on the screen under the pointer.</summary>
    public double Scale { get; }

    /// <summary>The pointer at the gesture, in physical pixels on the screen.</summary>
    public DrawingPoint Pointer { get; }

    /// <summary>Captures around the pointer, or null when the zone is empty or the capture fails.</summary>
    public static ScreenShot? Take(DrawingPoint pointer)
    {
        HMONITOR monitor = PInvoke.MonitorFromPoint(pointer, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        double scale = PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded
            ? dpi / 96.0
            : 1;
        var monitorInfo = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, ref monitorInfo);
        RECT area = monitorInfo.rcMonitor;

        HWND root = PInvoke.GetAncestor(PInvoke.WindowFromPoint(pointer), GET_ANCESTOR_FLAGS.GA_ROOT);
        if (root.Value is not null && PInvoke.GetWindowRect(root, out RECT window))
        {
            area = new RECT
            {
                left = Math.Max(area.left, window.left),
                top = Math.Max(area.top, window.top),
                right = Math.Min(area.right, window.right),
                bottom = Math.Min(area.bottom, window.bottom),
            };
        }

        int left = Math.Max(area.left, pointer.X - (int)(HalfWidth * scale));
        int right = Math.Min(area.right, pointer.X + (int)(HalfWidth * scale));
        int top = Math.Max(area.top, pointer.Y - (int)(HalfHeight * scale));
        int bottom = Math.Min(area.bottom, pointer.Y + (int)(HalfHeight * scale));
        int width = right - left;
        int height = bottom - top;
        if (width < 8 || height < 8)
        {
            return null;
        }

        HDC screen = PInvoke.GetDC(default);
        HDC memory = PInvoke.CreateCompatibleDC(screen);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(screen, width, height);
        HGDIOBJ previous = PInvoke.SelectObject(memory, bitmap);
        try
        {
            if (!PInvoke.BitBlt(memory, 0, 0, width, height, screen, left, top, ROP_CODE.SRCCOPY))
            {
                return null;
            }

            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = width,
                    biHeight = -height, // rows from the top
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0, // BI_RGB
                },
            };
            var pixels = new byte[width * height * 4];
            fixed (byte* target = pixels)
            {
                if (PInvoke.GetDIBits(memory, bitmap, 0, (uint)height, target, &info, DIB_USAGE.DIB_RGB_COLORS) == 0)
                {
                    return null;
                }
            }

            return new ScreenShot(pixels, left, top, width, height, scale, pointer);
        }
        finally
        {
            PInvoke.SelectObject(memory, previous);
            PInvoke.DeleteObject(bitmap);
            PInvoke.DeleteDC(memory);
            PInvoke.ReleaseDC(default, screen);
        }
    }

    /// <summary>Captures around the pointer; null when the capture fails, whatever the reason.</summary>
    public static ScreenShot? TryTake(DrawingPoint pointer)
    {
        try
        {
            return Take(pointer);
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Screen capture: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Whether the area around the pointer is of a single color: a protected video, which the browser removes
    /// from captures. Hoova says so instead of reading nothing.
    /// </summary>
    public bool IsBlankAroundPointer()
    {
        int half = (int)(BlankBox * Scale);
        int x0 = Math.Max(0, Pointer.X - Left - half), x1 = Math.Min(Width, Pointer.X - Left + half);
        int y0 = Math.Max(0, Pointer.Y - Top - half), y1 = Math.Min(Height, Pointer.Y - Top + half);
        if (x1 <= x0 || y1 <= y0)
        {
            return false;
        }

        Span<int> low = [255, 255, 255];
        Span<int> high = [0, 0, 0];
        for (int y = y0; y < y1; y++)
        {
            int row = y * Width * 4;
            for (int x = x0; x < x1; x++)
            {
                int at = row + (x * 4);
                for (int channel = 0; channel < 3; channel++)
                {
                    int value = Pixels[at + channel];
                    low[channel] = Math.Min(low[channel], value);
                    high[channel] = Math.Max(high[channel], value);
                }
            }
        }

        return high[0] - low[0] <= 8 && high[1] - low[1] <= 8 && high[2] - low[2] <= 8;
    }
}
