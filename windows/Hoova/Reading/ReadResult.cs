using Hoova.Core;

namespace Hoova.Reading;

/// <summary>What a reading gave, and how long it took.</summary>
/// <param name="Capture">What to explain; null when no text was read.</param>
/// <param name="Unreadable">
/// No text, and the area under the pointer is of a single color: most likely a video protected against copying.
/// </param>
/// <param name="Elapsed">How long the reading took.</param>
internal sealed record ReadResult(Capture? Capture, bool Unreadable, TimeSpan Elapsed);

/// <summary>How the text was read, in more detail than <see cref="CaptureMethod"/>, for the log.</summary>
internal enum ReadingMethod
{
    /// <summary>The selection of the app in front, through UI Automation.</summary>
    FocusedSelection,

    /// <summary>A selection in the content under the pointer, through UI Automation.</summary>
    SelectionUnderPointer,

    /// <summary>The selection, copied with Ctrl+C, the clipboard then put back.</summary>
    ClipboardCopy,

    /// <summary>The word under the pointer, through UI Automation.</summary>
    WordUnderPointer,

    /// <summary>The word under the pointer, read on the screen (Windows OCR).</summary>
    ScreenOcr,
}

/// <summary>What one way of reading found, before the title is added.</summary>
internal sealed record Found(
    string Term, string Context, string? Before, string? After, string? Beginning, ReadingMethod Method)
{
    /// <summary>The context hardly says more than the term: it does not help the model (TextReader.swift).</summary>
    public bool IsShort => Short(Term, Context);

    /// <summary>Whether a context hardly says more than its term.</summary>
    public static bool Short(string term, string context) => context.Length < term.Length + 40;

    /// <summary>Where the term is on the screen, in physical pixels: the word lights up there. Null when unknown.</summary>
    public CaptureAnchor? Anchor { get; init; }

    /// <summary>What the brain is told of the way the text was read.</summary>
    public CaptureMethod CaptureMethod => Method switch
    {
        ReadingMethod.FocusedSelection or ReadingMethod.SelectionUnderPointer => CaptureMethod.Selection,
        ReadingMethod.ClipboardCopy => CaptureMethod.Clipboard,
        ReadingMethod.ScreenOcr => CaptureMethod.Ocr,
        _ => CaptureMethod.Accessibility,
    };
}
