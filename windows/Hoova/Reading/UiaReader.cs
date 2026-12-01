using System.Diagnostics;
using System.Runtime.InteropServices;
using Hoova.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Reading;

/// <summary>
/// Reads text through UI Automation, Windows' accessibility: the selection of the app in front, a selection or
/// the word under the pointer, with the paragraph, the text around it and the title of the window. Create and
/// use it on the reading thread only (multithreaded COM), never on the interface thread. Short timeouts: an app
/// that does not answer never freezes Hoova. Hoova's own windows are never queried. Nothing read is logged:
/// only kinds, lengths and errors.
/// </summary>
internal sealed unsafe class UiaReader : IDisposable
{
    // The Mac's limits (TextAround.swift, AccessibilityReader.swift).
    private const int WordContextLength = 700;
    private const int SelectionContextLength = 900;
    private const int BeginningLength = 1_500;
    private const int BeforeLength = 10_000;
    private const int AfterLength = 3_000;
    private const int TitleLength = 150;
    private const int MaxTermLength = 2_000;
    private const int MaxParagraphLength = 20_000;

    /// <summary>The Mac waits 0.2 to 0.3 s for an app.</summary>
    private const uint TimeoutMilliseconds = 300;

    /// <summary>How far from its word, or its selection, the pointer may be, in points (AccessibilityReader.swift).</summary>
    private const double WordTolerance = 3;
    private const double SelectionTolerance = 4;

    /// <summary>How far up the tree to look for the element that holds the text (a web page, an editor).</summary>
    private const int MaxDepth = 10;

    private static readonly uint s_processId = (uint)Environment.ProcessId;

    private IUIAutomation2* _automation;

    /// <summary>Creates the UI Automation client, on a thread where COM is initialized as multithreaded.</summary>
    public UiaReader()
    {
        IUIAutomation2* automation;
        CUIAutomation8.CreateInstance(out automation).ThrowOnFailure();
        automation->ConnectionTimeout = TimeoutMilliseconds;
        automation->TransactionTimeout = TimeoutMilliseconds;
        _automation = automation;
    }

    public void Dispose()
    {
        Release(_automation);
        _automation = null;
    }

    /// <summary>The title of the window in front, unless it is Hoova's.</summary>
    public static string? ForegroundTitle() => TitleOf(PInvoke.GetForegroundWindow());

    /// <summary>
    /// The title of the window under a point of the screen: the word under the pointer belongs to it, even when another
    /// app is in front.
    /// </summary>
    public static string? TitleAt(DrawingPoint point) =>
        TitleOf(PInvoke.GetAncestor(PInvoke.WindowFromPoint(point), GET_ANCESTOR_FLAGS.GA_ROOT));

    private static string? TitleOf(HWND window)
    {
        if (window.Value is null || IsHoova(window))
        {
            return null;
        }

        Span<char> buffer = stackalloc char[512];
        int length = PInvoke.GetWindowText(window, buffer);
        string title = TextTools.Clean(buffer[..Math.Max(0, length)].ToString());
        return title.Length == 0 ? null : title.Length > TitleLength ? title[..TitleLength] : title;
    }

    /// <summary>Whether a window belongs to Hoova.</summary>
    public static bool IsHoova(HWND window)
    {
        uint process;
        PInvoke.GetWindowThreadProcessId(window, &process);
        return process == s_processId;
    }

    /// <summary>The selection of the app in front, wherever the pointer is.</summary>
    public Found? FocusedSelection()
    {
        HWND front = PInvoke.GetForegroundWindow();
        if (front.Value is null || IsHoova(front))
        {
            return null;
        }

        IUIAutomationElement* focused = null;
        IUIAutomationTextPattern* text = null;
        try
        {
            focused = _automation->GetFocusedElement();
            if (focused is null || focused->CurrentProcessId == s_processId)
            {
                return null;
            }

            text = FindTextPattern(focused);
            return text is null ? null : SelectionIn(text, ReadingMethod.FocusedSelection);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Focused selection: {e.GetType().Name} {e.HResult:X8}");
            return null;
        }
        finally
        {
            Release(text);
            Release(focused);
        }
    }

    /// <summary>A selection in the content under the pointer: apps whose focus is not where the text is.</summary>
    public Found? SelectionUnderPointer(DrawingPoint point)
    {
        IUIAutomationTextPattern* text = null;
        try
        {
            text = TextPatternAt(point);
            return text is null ? null : SelectionIn(text, ReadingMethod.SelectionUnderPointer, under: point);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Selection under the pointer: {e.GetType().Name} {e.HResult:X8}");
            return null;
        }
        finally
        {
            Release(text);
        }
    }

    /// <summary>The word under the pointer, with its paragraph and the text around it.</summary>
    public Found? WordUnderPointer(DrawingPoint point)
    {
        IUIAutomationTextPattern* text = null;
        IUIAutomationTextRange* caret = null;
        IUIAutomationTextRange* word = null;
        try
        {
            text = TextPatternAt(point);
            if (text is null)
            {
                return null;
            }

            caret = text->RangeFromPoint(point);
            if (caret is null)
            {
                return null;
            }

            word = caret->Clone();
            word->ExpandToEnclosingUnit(TextUnit.TextUnit_Word);

            // The word must really be under the pointer: otherwise the screen is read.
            if (!IsUnder(word, point, WordTolerance))
            {
                Debug.WriteLine("Word under the pointer: the app gave a word elsewhere, so the screen is read");
                return null;
            }

            string term = TextTools.CleanWord(TextOf(word, 200));
            return term.Length == 0 ? null : Around(text, word, term, WordContextLength, ReadingMethod.WordUnderPointer);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Word under the pointer: {e.GetType().Name} {e.HResult:X8}");
            return null;
        }
        finally
        {
            Release(word);
            Release(caret);
            Release(text);
        }
    }

    /// <param name="under">For a selection under the pointer: it must really be there.</param>
    private static Found? SelectionIn(IUIAutomationTextPattern* text, ReadingMethod method, DrawingPoint? under = null)
    {
        IUIAutomationTextRangeArray* ranges = text->GetSelection();
        IUIAutomationTextRange* range = null;
        try
        {
            if (ranges is null || ranges->Length == 0)
            {
                return null;
            }

            range = ranges->GetElement(0);
            if (under is { } point && !IsUnder(range, point, SelectionTolerance))
            {
                return null;
            }

            string selected = TextTools.CleanSelection(TextOf(range, MaxTermLength));
            return selected.Length == 0 ? null : Around(text, range, selected, SelectionContextLength, method);
        }
        finally
        {
            Release(range);
            Release(ranges);
        }
    }

    /// <summary>The paragraph of the term, the text before and after it, and the beginning of the document.</summary>
    private static Found Around(
        IUIAutomationTextPattern* text, IUIAutomationTextRange* termRange, string term, int maxContext, ReadingMethod method)
    {
        string context = term;
        string? before = null, after = null, beginning = null;
        CaptureAnchor? anchor = Frame(termRange);
        IUIAutomationTextRange* paragraph = null;
        try
        {
            paragraph = termRange->Clone();
            paragraph->ExpandToEnclosingUnit(TextUnit.TextUnit_Paragraph);
            string paragraphText = TextTools.Clean(TextOf(paragraph, MaxParagraphLength));

            // A selection longer than its paragraph is its own context.
            context = paragraphText.Length > term.Length ? TextTools.Window(paragraphText, term, maxContext) : term;
            before = Beside(paragraph, ahead: false, BeforeLength);
            after = Beside(paragraph, ahead: true, AfterLength);
            if (before is { Length: >= BeforeLength - 1 })
            {
                beginning = Beginning(text); // the passage is further than the text before
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Text around: {e.GetType().Name} {e.HResult:X8}"); // what was read so far still counts
        }
        finally
        {
            Release(paragraph);
        }

        return new Found(term, context, before, after, beginning, method) { Anchor = anchor };
    }

    /// <summary>
    /// Where a range is on the screen: the union of its rectangles, one per line, in physical pixels (Hoova is aware of
    /// each screen's scale). Null when the app gives none.
    /// </summary>
    private static CaptureAnchor? Frame(IUIAutomationTextRange* range)
    {
        SAFEARRAY* rectangles = null;
        try
        {
            rectangles = range->GetBoundingRectangles();
            if (rectangles is null || PInvoke.SafeArrayGetUBound(rectangles, 1, out int upper).Failed || upper < 3)
            {
                return null;
            }

            double* values;
            if (PInvoke.SafeArrayAccessData(rectangles, (void**)&values).Failed)
            {
                return null;
            }

            try
            {
                double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
                for (int i = 0; i + 3 <= upper; i += 4)
                {
                    left = Math.Min(left, values[i]);
                    top = Math.Min(top, values[i + 1]);
                    right = Math.Max(right, values[i] + values[i + 2]);
                    bottom = Math.Max(bottom, values[i + 1] + values[i + 3]);
                }

                return right > left && bottom > top ? new CaptureAnchor(left, top, right - left, bottom - top) : null;
            }
            finally
            {
                PInvoke.SafeArrayUnaccessData(rectangles);
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Frame of the term: {e.GetType().Name} {e.HResult:X8}"); // the card stays at the pointer
            return null;
        }
        finally
        {
            if (rectangles is not null)
            {
                PInvoke.SafeArrayDestroy(rectangles);
            }
        }
    }

    /// <summary>
    /// Whether a range is really under the pointer, within a few points (AccessibilityReader.swift). An app may give the
    /// nearest word in a margin, or the start of the paragraph for a point it does not place (Chrome while it builds its
    /// tree, the PDF files in Edge, 29 November). A range without a frame is not trusted either.
    /// </summary>
    private static bool IsUnder(IUIAutomationTextRange* range, DrawingPoint point, double tolerance)
    {
        if (Frame(range) is not { } frame)
        {
            return false;
        }

        double scale = 1;
        HMONITOR monitor = PInvoke.MonitorFromPoint(point, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded)
        {
            scale = dpi / 96.0;
        }

        double margin = tolerance * scale;
        return point.X >= frame.X - margin && point.X <= frame.X + frame.Width + margin
            && point.Y >= frame.Y - margin && point.Y <= frame.Y + frame.Height + margin;
    }

    /// <summary>Up to <paramref name="length"/> characters just before, or just after, a range.</summary>
    private static string? Beside(IUIAutomationTextRange* paragraph, bool ahead, int length)
    {
        IUIAutomationTextRange* range = null;
        try
        {
            range = paragraph->Clone();
            if (ahead)
            {
                range->MoveEndpointByRange(
                    TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start, paragraph,
                    TextPatternRangeEndpoint.TextPatternRangeEndpoint_End);
                range->MoveEndpointByUnit(
                    TextPatternRangeEndpoint.TextPatternRangeEndpoint_End, TextUnit.TextUnit_Character, length);
            }
            else
            {
                range->MoveEndpointByRange(
                    TextPatternRangeEndpoint.TextPatternRangeEndpoint_End, paragraph,
                    TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start);
                range->MoveEndpointByUnit(
                    TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start, TextUnit.TextUnit_Character, -length);
            }

            return TextTools.Optional(TextOf(range, length));
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Text {(ahead ? "after" : "before")}: {e.GetType().Name} {e.HResult:X8}");
            return null;
        }
        finally
        {
            Release(range);
        }
    }

    private static string? Beginning(IUIAutomationTextPattern* text)
    {
        IUIAutomationTextRange* document = null;
        try
        {
            document = text->DocumentRange;
            return TextTools.Optional(TextOf(document, BeginningLength));
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Beginning: {e.GetType().Name} {e.HResult:X8}");
            return null;
        }
        finally
        {
            Release(document);
        }
    }

    /// <summary>The text pattern under a point, unless the window there is Hoova's.</summary>
    private IUIAutomationTextPattern* TextPatternAt(DrawingPoint point)
    {
        HWND window = PInvoke.WindowFromPoint(point);
        if (window.Value is null || IsHoova(window))
        {
            return null;
        }

        IUIAutomationElement* element = _automation->ElementFromPoint(point);
        try
        {
            return element is null ? null : FindTextPattern(element);
        }
        finally
        {
            Release(element);
        }
    }

    /// <summary>The text pattern of an element, or of its nearest ancestor that has one.</summary>
    private IUIAutomationTextPattern* FindTextPattern(IUIAutomationElement* element)
    {
        IUIAutomationTreeWalker* walker = _automation->RawViewWalker;
        IUIAutomationElement* current = element;
        current->AddRef();
        try
        {
            for (int depth = 0; current is not null && depth < MaxDepth; depth++)
            {
                Guid iid = IUIAutomationTextPattern.IID_Guid;
                var text = (IUIAutomationTextPattern*)current->GetCurrentPatternAs(UIA_PATTERN_ID.UIA_TextPatternId, &iid);
                if (text is not null)
                {
                    return text;
                }

                IUIAutomationElement* parent = walker->GetParentElement(current);
                Release(current);
                current = parent;
            }

            return null;
        }
        finally
        {
            Release(current);
            Release(walker);
        }
    }

    private static string TextOf(IUIAutomationTextRange* range, int maxLength)
    {
        BSTR text = range->GetText(maxLength);
        try
        {
            return text.Value is null ? string.Empty : Marshal.PtrToStringBSTR((nint)text.Value);
        }
        finally
        {
            PInvoke.SysFreeString(text);
        }
    }

    private static void Release(void* pointer)
    {
        if (pointer is not null)
        {
            ((IUnknown*)pointer)->Release();
        }
    }
}
