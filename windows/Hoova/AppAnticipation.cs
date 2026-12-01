using System.Diagnostics;
using Hoova.Card;
using Hoova.Core;
using Hoova.Reading;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using DrawingPoint = System.Drawing.Point;

namespace Hoova;

/// <summary>
/// The head start, as in AppDelegate.swift on the Mac (startReading, rememberSelection): Hoova starts reading at the
/// first Ctrl, and reads a selection as soon as it is made; the model then reads the prompt before the gesture ends, and
/// at the gesture it only has to write. What is read stays in Hoova's memory; an external model only has its connection
/// opened: nothing is sent before the gesture.
/// </summary>
public partial class App
{
    /// <summary>A longer selection is remembered, but not prepared (AppDelegate.swift).</summary>
    private const int PreparedSelectionLength = 200;

    /// <summary>The reading of the first Ctrl serves at the second if the pointer moved this little, in points.</summary>
    private const double EarlySlop = 4;

    private static readonly TimeSpan EarlyLifetime = TimeSpan.FromSeconds(1);

    /// <summary>The time an app takes to update its selection, before it is read.</summary>
    private static readonly TimeSpan SelectionSettling = TimeSpan.FromMilliseconds(80);

    /// <summary>The reading started at the first Ctrl. Input thread.</summary>
    private EarlyReading? _early;

    /// <summary>The selection read when it was made, with the app it was made in.</summary>
    private RememberedSelection? _remembered;

    /// <summary>Counts the selection gestures: a reading that a newer one overtook is dropped.</summary>
    private int _selections;

    /// <summary>The preparation under way: a new one replaces it, and a gesture on another text stops it.</summary>
    private CancellationTokenSource? _preparation;

    /// <summary>
    /// A first Ctrl: the model comes back if it left memory after a pause, and Hoova starts reading under the pointer,
    /// without copying, to win the time of the second Ctrl; the model reads the prompt if the text comes before it. On a
    /// card or in the welcome, their word is given at once. Nothing to read just after a selection: its answer was
    /// prepared then. Input thread.
    /// </summary>
    private void OnFirstTap()
    {
        _early = null;
        _interface?.TryEnqueue(() => _ = PrepareAsync()); // the model, back after a pause; a provider's connection
        if (_reader is not { } reader || _input is not { } input || !PInvoke.GetCursorPos(out DrawingPoint pointer))
        {
            return;
        }

        PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), out uint process);
        CardWindow? card = CardUnder(pointer);
        if (card is not null || process == (uint)Environment.ProcessId)
        {
            _interface?.TryEnqueue(() =>
            {
                Capture? given = card is not null ? card.CaptureAt(pointer)
                    : _setup is { IsInFront: true } setup ? setup.CaptureAt(pointer)
                    : null;
                if (given is not null)
                {
                    Prepare(given);
                }
            });
            return;
        }

        if (_selection.SelectionIsLikely)
        {
            return;
        }

        var early = new EarlyReading(
            pointer, Stopwatch.GetTimestamp(),
            reader.ReadAsync(pointer, selectionLikely: false, ScreenShot.TryTake(pointer), input.Window));
        _early = early;
        _ = PrepareEarlyAsync(early);
    }

    /// <summary>The text of the first Ctrl, read before the second came: the model can read its prompt already.</summary>
    private async Task PrepareEarlyAsync(EarlyReading early)
    {
        ReadResult read = await early.Reading;
        if (read.Capture is { } capture && ReferenceEquals(Volatile.Read(ref _early), early))
        {
            Prepare(capture);
        }
    }

    /// <summary>
    /// At the second Ctrl: the reading of the first, if the pointer stayed, within a second, with no selection to read
    /// (AppDelegate.swift). Input thread.
    /// </summary>
    private Task<ReadResult>? TakeEarlyReading(DrawingPoint pointer, bool selectionLikely)
    {
        EarlyReading? early = _early;
        _early = null;
        return early is not null && !selectionLikely && IsNear(early.Pointer, pointer)
            && Stopwatch.GetElapsedTime(early.Start) < EarlyLifetime
            ? early.Reading
            : null;
    }

    /// <summary>
    /// A selection gesture ended: the selection is read now, before any key, as some sites clear it at the first one. At
    /// the gesture, it serves as it was read, and its answer is prepared. Input thread.
    /// </summary>
    private void OnSelectionMade()
    {
        int selection = Interlocked.Increment(ref _selections);
        Volatile.Write(ref _remembered, null);
        if (_reader is null || !PInvoke.GetCursorPos(out DrawingPoint pointer) || CardUnder(pointer) is not null)
        {
            return; // a selection in a card: the card gives it at the gesture
        }

        PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), out uint process);
        if (process != (uint)Environment.ProcessId)
        {
            _ = RememberSelectionAsync(pointer, process, selection);
        }
    }

    private async Task RememberSelectionAsync(DrawingPoint pointer, uint process, int selection)
    {
        await Task.Delay(SelectionSettling);
        if (Volatile.Read(ref _selections) != selection || _reader is not { } reader)
        {
            return;
        }

        ReadResult read = await reader.ReadSelectionAsync(pointer);
        if (read.Capture is not { } capture || Volatile.Read(ref _selections) != selection)
        {
            return;
        }

        Volatile.Write(ref _remembered, new RememberedSelection(capture, process));
        if (capture.Term.Length <= PreparedSelectionLength)
        {
            Prepare(capture); // the model reads the prompt now: at the gesture, it will only have to write
        }
    }

    /// <summary>The selection read when it was made, if it was made in the app in front.</summary>
    private Capture? RememberedIn(uint process) =>
        Volatile.Read(ref _remembered) is { } remembered && remembered.Process == process ? remembered.Capture : null;

    /// <summary>Has the model read the prompt of a text ahead of the gesture, instead of the preparation under way.</summary>
    private void Prepare(Capture capture)
    {
        var preparation = new CancellationTokenSource();
        Interlocked.Exchange(ref _preparation, preparation)?.Cancel();
        _interface?.TryEnqueue(() => _ = PrepareTextAsync(capture, preparation.Token));
    }

    /// <summary>
    /// The model comes into memory first, out of reach of a cancellation: only the reading of the prompt stops. A failure
    /// is told by the menu and by the explanation. Interface thread.
    /// </summary>
    private async Task PrepareTextAsync(Capture capture, CancellationToken token)
    {
        await PrepareAsync();
        long start = Stopwatch.GetTimestamp();
        try
        {
            await _engine.PrepareAsync(capture, token);
            Debug.WriteLine(
                $"Prepared ({capture.Method}): term {capture.Term.Length}, in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Debug.WriteLine("Preparation stopped: the gesture is about another text");
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Preparation failed: {(e as EngineException)?.Error.ToString() ?? e.GetType().Name}");
        }
    }

    /// <summary>The gesture is about another text: the preparation under way would only delay it.</summary>
    private void StopPreparation() => Interlocked.Exchange(ref _preparation, null)?.Cancel();

    /// <summary>Two points of the screen, in physical pixels, at most 4 points apart (AppDelegate.swift).</summary>
    private static bool IsNear(DrawingPoint a, DrawingPoint b)
    {
        double scale = 1;
        HMONITOR monitor = PInvoke.MonitorFromPoint(b, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy)) <= EarlySlop * scale;
    }

    /// <summary>A reading started at a first Ctrl: where and when, and the reading itself.</summary>
    private sealed record EarlyReading(DrawingPoint Pointer, long Start, Task<ReadResult> Reading);

    /// <summary>A selection read when it was made, and the process of the app it was made in.</summary>
    private sealed record RememberedSelection(Capture Capture, uint Process);
}
