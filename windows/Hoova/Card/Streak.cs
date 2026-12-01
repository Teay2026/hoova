using System.Diagnostics;

namespace Hoova.Card;

/// <summary>
/// How Hoova arrives on a new card (CardView): its level in the streak; whether this card is the one of its final
/// awakening; whether it is the card of Hoova on Hoova; and whether it comes by flight from the other card.
/// </summary>
internal readonly record struct CardLook(int Level, bool Awakening, bool Nested, bool Flying);

/// <summary>
/// The streak of explanations (joinStreak in Popup.swift): explanations less than 5 minutes apart wake Hoova up, at the
/// second, fully at the third. An explanation that fails, or a reading that finds nothing, leaves the streak. Shared by
/// both cards. Interface thread.
/// </summary>
internal sealed class Streak
{
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(5);

    private int _count;
    private long? _last;
    private bool _inStreak;

    /// <summary>For a new card: its level, and whether Hoova awakens fully on it (the third explanation in a row).</summary>
    public (int Level, bool Awakening) Join(CardContent content)
    {
        long now = Stopwatch.GetTimestamp();
        if (_last is { } last && Stopwatch.GetElapsedTime(last, now) > Calm)
        {
            _count = 0;
        }

        _inStreak = IsExplanation(content);
        if (_inStreak)
        {
            _count++;
            _last = now;
        }

        return (Math.Clamp(_count, 1, 3), _inStreak && _count == 3);
    }

    /// <summary>The card shows new content: a message instead of an explanation leaves the streak.</summary>
    public void Follow(CardContent content)
    {
        if (_inStreak && !IsExplanation(content))
        {
            _inStreak = false;
            _count = Math.Max(_count - 1, 0);
        }
    }

    private static bool IsExplanation(CardContent content) =>
        content.Phase is CardPhase.Reading or CardPhase.WaitingModel or CardPhase.Writing or CardPhase.Done;
}
