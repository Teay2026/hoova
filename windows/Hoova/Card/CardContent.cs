using Hoova.Core;

namespace Hoova.Card;

/// <summary>Where the card is in an explanation (PopupModel.Phase in Popup.swift on the Mac).</summary>
internal enum CardPhase
{
    /// <summary>Reading the text under the pointer.</summary>
    Reading,

    /// <summary>The model is coming into memory: at the first launch, and after a pause.</summary>
    WaitingModel,

    /// <summary>The explanation is being written.</summary>
    Writing,

    /// <summary>The explanation is complete.</summary>
    Done,

    /// <summary>No text under the pointer.</summary>
    NothingFound,

    /// <summary>Nothing but one color under the pointer: most likely a video protected against copying.</summary>
    Blank,

    /// <summary>The explanation failed; <see cref="CardContent.Failure"/> says why.</summary>
    Failed,
}

/// <summary>What the card shows, replaced as the explanation is written (PopupModel on the Mac).</summary>
internal sealed record CardContent(CardPhase Phase)
{
    /// <summary>The word or the selection explained.</summary>
    public string Term { get; init; } = "";

    /// <summary>The explanation written so far.</summary>
    public string Text { get; init; } = "";

    /// <summary>The title of the page or document read, above the term: it shows in which context Hoova understood.</summary>
    public string? Title { get; init; }

    /// <summary>Where the explanation comes from, once complete.</summary>
    public ExplanationSource? Source { get; init; }

    /// <summary>The model said it was not sure.</summary>
    public bool Uncertain { get; init; }

    /// <summary>While reading: the reading of the screen is slow, Windows is preparing its text recognition.</summary>
    public bool LearningToRead { get; init; }

    /// <summary>Why the explanation failed, in a sentence.</summary>
    public string? Failure { get; init; }
}
