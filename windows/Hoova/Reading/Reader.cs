using System.Collections.Concurrent;
using System.Diagnostics;
using Hoova.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Com;
using Windows.Win32.UI.HiDpi;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Reading;

/// <summary>What a reader may use. Tests turn some of it off.</summary>
/// <param name="ReadFocusedSelection">
/// The selection of the app in front. Tests turn it off: they must never read what the user selected elsewhere.
/// </param>
/// <param name="UseAccessibility">UI Automation. Off, only the screen is read.</param>
/// <param name="AllowCopy">The Ctrl+C fallback, after a recent selection gesture.</param>
internal sealed record ReaderOptions(bool ReadFocusedSelection = true, bool UseAccessibility = true, bool AllowCopy = true);

/// <summary>
/// Reads what to explain, in the order of TextReader.swift on the Mac: the selection of the app in front; after a
/// recent selection gesture, a selection under the pointer, the selection read when it was made, then a copy (Ctrl+C);
/// the word under the pointer through UI Automation; and last, the word read on the screen (OCR). A context that says
/// hardly more than the term is completed by the paragraph read on the screen. Everything runs on a thread of its own,
/// where Windows' text recognition is prepared at launch.
/// </summary>
internal sealed class Reader : IDisposable
{
    /// <summary>A copied selection shorter than this looks for its paragraph around it (TextReader.swift).</summary>
    private const int LongSelection = 200;

    private readonly BlockingCollection<Request> _requests = [];
    private readonly ReaderOptions _options;

    public Reader(ReaderOptions? options = null)
    {
        _options = options ?? new ReaderOptions();
        new Thread(Run) { IsBackground = true, Name = "Hoova reader" }.Start();
    }

    /// <summary>Reads at a point of the screen, in physical pixels. Never fails: a failure reads nothing.</summary>
    /// <param name="pointer">Where the pointer was at the gesture.</param>
    /// <param name="selectionLikely">A selection gesture was made recently.</param>
    /// <param name="screen">The screen captured at the gesture, before the card showed.</param>
    /// <param name="clipboardOwner">A window of Hoova's whose thread handles messages, for the clipboard.</param>
    /// <param name="remembered">The selection read when it was made, in the app in front: it serves instead of a copy.</param>
    public Task<ReadResult> ReadAsync(
        DrawingPoint pointer, bool selectionLikely, ScreenShot? screen, HWND clipboardOwner, Capture? remembered = null) =>
        Enqueue(pointer, selectionLikely, screen, clipboardOwner, remembered, selectionOnly: false);

    /// <summary>
    /// Reads the selection just made, before any key (rememberSelection in AppDelegate.swift): some sites clear it as soon
    /// as a key is pressed. Through UI Automation only, never a copy; when the app gives too little around it, its
    /// paragraph is read on the screen. Never fails: a failure reads nothing.
    /// </summary>
    public Task<ReadResult> ReadSelectionAsync(DrawingPoint pointer) =>
        Enqueue(pointer, selectionLikely: true, screen: null, clipboardOwner: default, remembered: null, selectionOnly: true);

    public void Dispose() => _requests.CompleteAdding();

    private Task<ReadResult> Enqueue(
        DrawingPoint pointer, bool selectionLikely, ScreenShot? screen, HWND clipboardOwner, Capture? remembered, bool selectionOnly)
    {
        var request = new Request(
            pointer, selectionLikely, screen, clipboardOwner, remembered, selectionOnly,
            new TaskCompletionSource<ReadResult>(TaskCreationOptions.RunContinuationsAsynchronously));
        _requests.Add(request);
        return request.Result.Task;
    }

    private void Run()
    {
        PInvoke.CoInitializeEx(COINIT.COINIT_MULTITHREADED);
        UiaReader? accessibility = null;
        if (_options.UseAccessibility)
        {
            try
            {
                accessibility = new UiaReader();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"UI Automation unavailable: {e.GetType().Name} {e.HResult:X8}");
            }
        }

        // Windows prepares its text recognition now, not at the first reading on the screen (ScreenOCRReader.prewarm).
        try
        {
            ScreenOcr.Prewarm();
        }
        catch (Exception e)
        {
            Debug.WriteLine($"OCR preparation: {e.GetType().Name} {e.HResult:X8}");
        }

        foreach (Request request in _requests.GetConsumingEnumerable())
        {
            long start = Stopwatch.GetTimestamp();
            ReadResult? result = null;
            try
            {
                result = Read(accessibility, request, start);
            }
            catch (Exception e)
            {
                Debug.WriteLine($"Reading failed: {e.GetType().Name} {e.HResult:X8}");
            }

            request.Result.TrySetResult(result ?? new ReadResult(null, false, Stopwatch.GetElapsedTime(start)));
        }

        accessibility?.Dispose();
    }

    private ReadResult Read(UiaReader? accessibility, Request request, long start)
    {
        Found? screenRead = null;
        bool screenTried = false;
        Found? Screen()
        {
            if (!screenTried)
            {
                screenTried = true;

                // A selection read as it is made has no capture of the screen: it is taken when needed.
                ScreenShot? shot = request.Screen ?? (request.SelectionOnly ? ScreenShot.TryTake(request.Pointer) : null);
                screenRead = shot is null ? null : Try(() => ScreenOcr.Read(shot), "OCR");
            }

            return screenRead;
        }

        Found? found = (_options.ReadFocusedSelection ? accessibility?.FocusedSelection() : null)
            ?? (request.SelectionLikely ? accessibility?.SelectionUnderPointer(request.Pointer) : null);
        bool contextFromSelection = false;
        if (!request.SelectionOnly)
        {
            if (request.Remembered is { } remembered)
            {
                // The selection read when it was made (TextReader.swift): the same one, with all that was read then, so
                // that the answer prepared then fits exactly; or that one when the app no longer gives its selection,
                // rather than a copy.
                if (found is null || (Same(found.Term, remembered.Term) && !Found.Short(remembered.Term, remembered.Context)))
                {
                    Capture kept = remembered with
                    {
                        Method = found is null ? CaptureMethod.Remembered : remembered.Method,
                        ContextFromSelection = true,
                        Anchor = Usable(remembered.Anchor, request.Pointer),
                    };
                    TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
                    Debug.WriteLine($"Read: the selection read when it was made ({kept.Method}), in {elapsed.TotalMilliseconds:F0} ms");
                    return new ReadResult(kept, false, elapsed);
                }

                // A short context: the one read at the selection, while the pointer was still on the text.
                if (found.IsShort && !Found.Short(remembered.Term, remembered.Context)
                    && TextTools.Fold(remembered.Context).Contains(TextTools.Needle(found.Term), StringComparison.Ordinal))
                {
                    found = found with { Context = remembered.Context };
                    contextFromSelection = true;
                }
            }

            found ??= (request.SelectionLikely && _options.AllowCopy ? Copied(accessibility, request, Screen) : null)
                ?? accessibility?.WordUnderPointer(request.Pointer)
                ?? Screen();
        }

        if (found is null)
        {
            return new ReadResult(null, request.Screen?.IsBlankAroundPointer() == true, Stopwatch.GetElapsedTime(start));
        }

        // A context that hardly says more than the term: the paragraph read on the screen, when it holds the term.
        if (found.IsShort && found.Method != ReadingMethod.ScreenOcr && Screen() is { } screen
            && TextTools.Fold(screen.Context).Contains(TextTools.Needle(found.Term), StringComparison.Ordinal))
        {
            found = found with
            {
                Context = screen.Context,
                Before = found.Before ?? screen.Before,
                After = found.After ?? screen.After,
            };
        }

        var capture = new Capture(found.Term, found.Context)
        {
            Before = found.Before,
            After = found.After,
            Beginning = found.Beginning,
            // The selection of the app in front belongs to its window; anything else, to the window under the pointer.
            Title = found.Method == ReadingMethod.FocusedSelection ? UiaReader.ForegroundTitle() : UiaReader.TitleAt(request.Pointer),
            DocumentText = DocumentText(found),
            Method = found.CaptureMethod,
            Anchor = Usable(found.Anchor, request.Pointer),
            ContextFromSelection = contextFromSelection,
        };
        TimeSpan took = Stopwatch.GetElapsedTime(start);
        Debug.WriteLine(
            $"Read{(request.SelectionOnly ? " the selection just made" : "")}: {found.Method}, term {found.Term.Length}, context "
            + $"{found.Context.Length}, before {found.Before?.Length ?? 0}, after {found.After?.Length ?? 0}, in {took.TotalMilliseconds:F0} ms");
        return new ReadResult(capture, false, took);
    }

    /// <summary>The same term, whatever its case and accents.</summary>
    private static bool Same(string a, string b) => TextTools.Fold(a) == TextTools.Fold(b);

    /// <summary>
    /// The frame of the term, kept only when it is credible (usable in AppDelegate.swift): not empty, not taller than
    /// 400 points, not farther than 250 points from the pointer. Apps sometimes give an empty frame for a selection, or
    /// the whole page's, and a remembered selection may have scrolled since. Otherwise none: the word does not light up.
    /// </summary>
    private static CaptureAnchor? Usable(CaptureAnchor? anchor, DrawingPoint pointer)
    {
        if (anchor is not { Width: > 0, Height: > 0 } frame)
        {
            return null;
        }

        double scale = 1;
        HMONITOR monitor = PInvoke.MonitorFromPoint(pointer, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        double dx = Math.Max(Math.Max(frame.X - pointer.X, 0), pointer.X - (frame.X + frame.Width));
        double dy = Math.Max(Math.Max(frame.Y - pointer.Y, 0), pointer.Y - (frame.Y + frame.Height));
        return frame.Height <= 400 * scale && Math.Sqrt((dx * dx) + (dy * dy)) <= 250 * scale ? frame : null;
    }

    /// <summary>
    /// All that was read of the document, in its order: an acronym's long form is looked for in it, as on the Mac,
    /// where it is often given at its first use, near the beginning.
    /// </summary>
    private static string? DocumentText(Found found)
    {
        string[] parts = [.. new[] { found.Beginning, found.Before, found.Context, found.After }.OfType<string>()];
        return parts.Length > 1 ? string.Join('\n', parts) : null;
    }

    /// <summary>The selection copied with Ctrl+C, with the paragraph that holds it when it can be found.</summary>
    private static Found? Copied(UiaReader? accessibility, Request request, Func<Found?> screen)
    {
        string? copied = ClipboardCopier.CopySelection(request.ClipboardOwner);
        if (copied is null)
        {
            return null;
        }

        string term = TextTools.CleanSelection(copied);
        if (term.Length >= LongSelection)
        {
            return new Found(term, term, null, null, null, ReadingMethod.ClipboardCopy); // its own context
        }

        string needle = TextTools.Needle(term);
        foreach (Found? around in new[] { accessibility?.WordUnderPointer(request.Pointer), screen() })
        {
            if (around is not null && TextTools.Fold(around.Context).Contains(needle, StringComparison.Ordinal))
            {
                return new Found(term, around.Context, around.Before, around.After, around.Beginning, ReadingMethod.ClipboardCopy);
            }
        }

        return new Found(term, term, null, null, null, ReadingMethod.ClipboardCopy);
    }

    private static Found? Try(Func<Found?> read, string what)
    {
        try
        {
            return read();
        }
        catch (Exception e)
        {
            Debug.WriteLine($"{what}: {e.GetType().Name} {e.HResult:X8}");
            return null;
        }
    }

    /// <param name="Remembered">The selection read when it was made, for a reading at the gesture.</param>
    /// <param name="SelectionOnly">The selection just made, read through UI Automation only.</param>
    private sealed record Request(
        DrawingPoint Pointer, bool SelectionLikely, ScreenShot? Screen, HWND ClipboardOwner, Capture? Remembered,
        bool SelectionOnly, TaskCompletionSource<ReadResult> Result);
}
