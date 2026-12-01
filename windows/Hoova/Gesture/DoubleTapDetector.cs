using System.Diagnostics;

namespace Hoova.Gesture;

/// <summary>The keys the gesture tells apart. Everything that is not a modifier is <see cref="Other"/>.</summary>
internal enum GestureKey
{
    Control,
    Shift,
    Alt,
    Windows,
    Other,
}

/// <summary>
/// Detects a double tap on the trigger key alone, with the same rule as DoubleTap.swift on the Mac: two short presses
/// (300 ms at most each), the second released at most 400 ms after the first, with no other key, modifier, click or
/// scroll in between. Shortcuts that use the key with another one (Ctrl+C, Ctrl+click…) never count. The key is set in
/// the settings, and counts at once. Pure logic, fed with monotonic timestamps (<see cref="Stopwatch.GetTimestamp"/>).
/// One thread only, except <see cref="Trigger"/>.
/// </summary>
internal sealed class DoubleTapDetector
{
    public static readonly TimeSpan MaxPress = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan MaxGap = TimeSpan.FromMilliseconds(400);

    /// <summary>The keys held, each with its side: the left and the right Ctrl are two keys.</summary>
    private readonly HashSet<(GestureKey Key, bool Right)> _held = [];

    /// <summary>Whether a key, on one side, is down now, as Windows sees it. Null: the keys held are trusted as they are.</summary>
    private readonly Func<GestureKey, bool, bool>? _isDown;
    private int _trigger = (int)TriggerKey.Control;
    private long? _pressedAt;
    private long? _lastTapAt;

    /// <param name="isDown">
    /// Whether a key, on one side, is down now, as Windows sees it: a key whose release never came is then forgotten.
    /// </param>
    public DoubleTapDetector(Func<GestureKey, bool, bool>? isDown = null) => _isDown = isDown;

    /// <summary>A first short tap, not knowing yet whether a second will follow: time enough to start reading.</summary>
    public event Action? FirstTap;

    /// <summary>The gesture: raised when the second tap is released.</summary>
    public event Action? DoubleTap;

    /// <summary>The key of the gesture. Safe from any thread: the next press uses it.</summary>
    public TriggerKey Trigger
    {
        get => (TriggerKey)Volatile.Read(ref _trigger);
        set => Volatile.Write(ref _trigger, (int)value);
    }

    public void KeyDown(GestureKey key, bool right, long timestamp)
    {
        if (key == GestureKey.Other)
        {
            Reset();
            return;
        }

        ForgetReleased(key, right);
        if (!_held.Add((key, right)))
        {
            return; // auto-repeat of a key already held
        }

        if (IsTrigger(key, right) && _held.Count == 1)
        {
            _pressedAt = timestamp; // the key down, alone
        }
        else
        {
            Reset(); // a combination of modifiers is not a tap
        }
    }

    public void KeyUp(GestureKey key, bool right, long timestamp)
    {
        if (key == GestureKey.Other)
        {
            return; // its press already reset the gesture
        }

        _held.Remove((key, right));
        if (!IsTrigger(key, right) || _pressedAt is not long pressed)
        {
            return;
        }

        _pressedAt = null;
        if (_held.Count != 0 || Stopwatch.GetElapsedTime(pressed, timestamp) > MaxPress)
        {
            Reset();
            return;
        }

        if (_lastTapAt is long last && Stopwatch.GetElapsedTime(last, timestamp) <= MaxGap)
        {
            _lastTapAt = null;
            DoubleTap?.Invoke();
        }
        else
        {
            _lastTapAt = timestamp;
            FirstTap?.Invoke();
        }
    }

    /// <summary>A click or a scroll: whatever was under way is not the gesture.</summary>
    public void Interrupt() => Reset();

    /// <summary>
    /// A key whose release never reached Hoova (released while a secure screen, or an app run as administrator, was in
    /// front) would stay held, and no tap would ever count again (29 November): the keys Windows sees up are forgotten,
    /// as the Mac reads its modifiers' real state (DoubleTap.swift).
    /// </summary>
    private void ForgetReleased(GestureKey pressed, bool right)
    {
        if (_isDown is not { } isDown || _held.Count == 0)
        {
            return;
        }

        int forgotten = _held.RemoveWhere(held => held != (pressed, right) && !isDown(held.Key, held.Right));
        if (forgotten > 0)
        {
            Debug.WriteLine($"Gesture: {forgotten} key(s) held without their release, forgotten");
        }
    }

    private bool IsTrigger(GestureKey key, bool right) => Trigger switch
    {
        TriggerKey.LeftControl => key == GestureKey.Control && !right,
        TriggerKey.RightControl => key == GestureKey.Control && right,
        TriggerKey.Shift => key == GestureKey.Shift,
        _ => key == GestureKey.Control,
    };

    private void Reset()
    {
        _pressedAt = null;
        _lastTapAt = null;
    }
}
