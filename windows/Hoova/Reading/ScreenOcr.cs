using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Hoova.Core;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Hoova.Reading;

/// <summary>
/// Reads the word under the pointer on a capture of the screen, with Windows' own OCR (Windows.Media.Ocr), in the
/// languages of the user's profile. Like ScreenOCRReader.swift on the Mac: the word under the pointer, else the
/// nearest within 14 effective pixels; its paragraph; and the text before and after it in the same column.
/// The last resort, for scanned PDF files, images, and apps that let nothing be read. Reading thread only.
/// </summary>
internal static class ScreenOcr
{
    /// <summary>The nearest word, when none is right under the pointer, in effective pixels.</summary>
    private const double MaxDistance = 14;

    private const int ContextLength = 700;

    /// <summary>The words drawn to prepare the recognition, in pixels.</summary>
    private const int WarmUpWidth = 240;
    private const int WarmUpHeight = 48;

    private static OcrEngine? s_engine;
    private static bool s_engineTried;

    /// <summary>
    /// Has Windows prepare its text recognition, on two words drawn in memory, at launch (ScreenOCRReader.prewarm): the
    /// first reading on the screen then waits no more. Nothing of the screen is read.
    /// </summary>
    public static void Prewarm()
    {
        if (Engine() is not { } engine || DrawnWords() is not { } pixels)
        {
            return;
        }

        long start = Stopwatch.GetTimestamp();
        using SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(), BitmapPixelFormat.Bgra8, WarmUpWidth, WarmUpHeight, BitmapAlphaMode.Ignore);
        OcrResult result = engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult();
        Debug.WriteLine($"OCR prepared in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms, {result.Lines.Count} line read");
    }

    public static Found? Read(ScreenShot shot)
    {
        if (Engine() is not { } engine)
        {
            return null;
        }

        long start = Stopwatch.GetTimestamp();
        OcrResult result;
        using (SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            shot.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8, shot.Width, shot.Height, BitmapAlphaMode.Ignore))
        {
            result = engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult();
        }

        var lines = new List<Line>();
        foreach (OcrLine line in result.Lines)
        {
            var words = line.Words.Select(word => new Word(word.Text, word.BoundingRect)).ToList();
            if (words.Count > 0)
            {
                lines.Add(new Line(line.Text, Union(words.Select(word => word.Box)), words));
            }
        }

        double x = shot.Pointer.X - shot.Left;
        double y = shot.Pointer.Y - shot.Top;
        Line? targetLine = null;
        Word? target = null;
        double best = MaxDistance * shot.Scale;
        foreach (Line line in lines)
        {
            foreach (Word word in line.Words)
            {
                double distance = Distance(word.Box, x, y);
                if (distance <= best)
                {
                    best = distance;
                    target = word;
                    targetLine = line;
                }
            }
        }

        Debug.WriteLine(
            $"OCR: {lines.Count} lines, word {(target is null ? "not found" : "found")} in "
            + $"{Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms");
        if (target is null || targetLine is null)
        {
            return null;
        }

        string term = TextTools.CleanWord(target.Text);
        if (term.Length == 0)
        {
            return null;
        }

        // The column of the term: the lines that overlap it by more than half of the narrower one, top to bottom.
        List<Line> column = lines
            .Where(line => Overlap(line.Box, targetLine.Box) > 0.5 * Math.Min(line.Box.Width, targetLine.Box.Width))
            .OrderBy(line => line.Box.Y)
            .ToList();
        int index = column.IndexOf(targetLine);

        // A paragraph ends where the gap between two lines is larger than most of a line's height.
        double gap = targetLine.Box.Height * 0.8;
        int first = index;
        while (first > 0 && column[first].Box.Y - Bottom(column[first - 1].Box) < gap)
        {
            first--;
        }

        int last = index;
        while (last < column.Count - 1 && column[last + 1].Box.Y - Bottom(column[last].Box) < gap)
        {
            last++;
        }

        string paragraph = TextTools.Clean(string.Join(' ', column.Skip(first).Take(last - first + 1).Select(line => line.Text)));
        string? before = TextTools.Optional(string.Join('\n', column.Take(first).Select(line => line.Text)));
        string? after = TextTools.Optional(string.Join('\n', column.Skip(last + 1).Select(line => line.Text)));
        return new Found(term, TextTools.Window(paragraph, term, ContextLength), before, after, null, ReadingMethod.ScreenOcr)
        {
            Anchor = new CaptureAnchor(shot.Left + target.Box.X, shot.Top + target.Box.Y, target.Box.Width, target.Box.Height),
        };
    }

    /// <summary>Windows' text recognition, in the languages of the user's profile; null when none has its OCR installed.</summary>
    private static OcrEngine? Engine()
    {
        if (!s_engineTried)
        {
            s_engineTried = true;
            s_engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (s_engine is null)
            {
                Debug.WriteLine("OCR: no language of the profile has its OCR installed");
            }
        }

        return s_engine;
    }

    /// <summary>"Hoova ready", black on white, drawn in memory: rows from the top, blue, green, red, unused.</summary>
    private static unsafe byte[]? DrawnWords()
    {
        HDC screen = PInvoke.GetDC(default); // only for a bitmap in the screen's format: nothing of the screen is read
        HDC memory = PInvoke.CreateCompatibleDC(screen);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(screen, WarmUpWidth, WarmUpHeight);
        using DeleteObjectHFONTSafeHandle font = PInvoke.CreateFont(
            -26, 0, 0, 0, 400, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET, FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS,
            FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.DEFAULT_QUALITY, 0, "Segoe UI");
        try
        {
            const string words = "Hoova ready";
            HGDIOBJ previousBitmap = PInvoke.SelectObject(memory, bitmap);
            HGDIOBJ previousFont = PInvoke.SelectObject(memory, (HGDIOBJ)font.DangerousGetHandle());
            PInvoke.PatBlt(memory, 0, 0, WarmUpWidth, WarmUpHeight, ROP_CODE.WHITENESS);
            PInvoke.TextOut(memory, 8, 8, words, words.Length);
            PInvoke.SelectObject(memory, previousFont);
            PInvoke.SelectObject(memory, previousBitmap); // GetDIBits wants the bitmap out of any device context

            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = WarmUpWidth,
                    biHeight = -WarmUpHeight, // rows from the top
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0, // BI_RGB
                },
            };
            var pixels = new byte[WarmUpWidth * WarmUpHeight * 4];
            fixed (byte* target = pixels)
            {
                return PInvoke.GetDIBits(memory, bitmap, 0, WarmUpHeight, target, &info, DIB_USAGE.DIB_RGB_COLORS) == 0 ? null : pixels;
            }
        }
        finally
        {
            PInvoke.DeleteObject(bitmap);
            PInvoke.DeleteDC(memory);
            PInvoke.ReleaseDC(default, screen);
        }
    }

    private static double Bottom(Rect box) => box.Y + box.Height;

    private static double Overlap(Rect a, Rect b) => Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);

    private static double Distance(Rect box, double x, double y)
    {
        double dx = Math.Max(Math.Max(box.X - x, 0), x - (box.X + box.Width));
        double dy = Math.Max(Math.Max(box.Y - y, 0), y - (box.Y + box.Height));
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static Rect Union(IEnumerable<Rect> boxes)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (Rect box in boxes)
        {
            left = Math.Min(left, box.X);
            top = Math.Min(top, box.Y);
            right = Math.Max(right, box.X + box.Width);
            bottom = Math.Max(bottom, box.Y + box.Height);
        }

        return new Rect(left, top, right - left, bottom - top);
    }

    private sealed record Word(string Text, Rect Box);

    private sealed record Line(string Text, Rect Box, List<Word> Words);
}
