namespace Hoova.Core;

/// <summary>What Hoova read under the pointer (Capture.swift on the Mac).</summary>
/// <param name="Term">The word under the pointer, or the selection.</param>
/// <param name="Context">The sentence and the paragraph around the term.</param>
public sealed record Capture(string Term, string Context)
{
    /// <summary>More text of the document, when there is some: an acronym's long form is looked for in it.</summary>
    public string? DocumentText { get; init; }

    /// <summary>The title of the page or document (the window's): it gives the subject.</summary>
    public string? Title { get; init; }

    /// <summary>The beginning of the document, when the app gives all its text and the passage is further on.</summary>
    public string? Beginning { get; init; }

    /// <summary>The text just before the term's paragraph. Wide: the prompt keeps what the model allows.</summary>
    public string? Before { get; init; }

    /// <summary>The text just after the term's paragraph. Wide too.</summary>
    public string? After { get; init; }

    /// <summary>Where the term is on the screen, in the app's coordinates; null when unknown.</summary>
    public CaptureAnchor? Anchor { get; init; }

    public CaptureMethod Method { get; init; } = CaptureMethod.Given;

    /// <summary>The context comes from the reading made when the text was selected, not at the gesture.</summary>
    public bool ContextFromSelection { get; init; }

    /// <summary>The text read around the passage, in characters as people see them: for the log.</summary>
    public int SurroundingCount => Graphemes.Count(Beginning) + Graphemes.Count(Before) + Graphemes.Count(After);
}

/// <summary>A rectangle on the screen: the app decides the coordinates (physical or effective pixels).</summary>
public readonly record struct CaptureAnchor(double X, double Y, double Width, double Height);

/// <summary>How the text was read, as on the Mac.</summary>
public enum CaptureMethod
{
    /// <summary>The word under the pointer, read through the accessibility of the app (UI Automation).</summary>
    Accessibility,

    /// <summary>The selected text, read through the accessibility of the app.</summary>
    Selection,

    /// <summary>The selected text, read when it was selected.</summary>
    Remembered,

    /// <summary>The selected text, copied with Ctrl+C.</summary>
    Clipboard,

    /// <summary>The selected text, read on the screen: the words highlighted in the selection color.</summary>
    ScreenSelection,

    /// <summary>Read on the screen by text recognition.</summary>
    Ocr,

    /// <summary>A word or passage chosen in Hoova's own card: a double Ctrl on its explanation.</summary>
    Popup,

    /// <summary>The word chosen in the sample sentence of the welcome window, to try the gesture.</summary>
    Setup,

    /// <summary>Given as is, for instance by the bench.</summary>
    Given,
}
