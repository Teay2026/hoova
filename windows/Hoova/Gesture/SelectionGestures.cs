using System.Diagnostics;
using Windows.Win32;
using DrawingPoint = System.Drawing.Point;

namespace Hoova.Gesture;

/// <summary>
/// Spots the gestures that select text, like SelectionGestures.swift on the Mac: a drag, a double or triple
/// click, Shift+click, Ctrl+A, Shift+arrows. A selection made less than 30 s ago, and not undone since by a plain
/// click, is likely: Hoova then also looks for a selection under the pointer. Fed from the input thread only.
/// </summary>
internal sealed class SelectionGestures
{
    private static readonly TimeSpan Recent = TimeSpan.FromSeconds(30);

    /// <summary>In physical pixels: a smaller move is a click, not a drag, and keeps a double click.</summary>
    private const int Slop = 4;

    private const ushort VK_A = 0x41;
    private const ushort VK_LEFT = 0x25; // the four arrows: 0x25 to 0x28
    private const ushort VK_DOWN = 0x28;

    private readonly TimeSpan _doubleClickTime = TimeSpan.FromMilliseconds(PInvoke.GetDoubleClickTime());
    private long? _lastSelection;
    private bool _shift;
    private bool _control;
    private bool _alt;
    private bool _selectingClick;
    private DrawingPoint _pressedAt;
    private long _lastClickTime;
    private DrawingPoint _lastClickPoint;

    /// <summary>A selection gesture just ended: the time to read the selection, before any key (SelectionGestures.swift).</summary>
    public event Action? SelectionMade;

    /// <summary>A selection made less than 30 s ago, and not undone since by a plain click.</summary>
    public bool SelectionIsLikely => _lastSelection is long at && Stopwatch.GetElapsedTime(at) < Recent;

    public void LeftButtonDown(DrawingPoint point, long timestamp)
    {
        bool doubleClick = _lastClickTime != 0
            && Stopwatch.GetElapsedTime(_lastClickTime, timestamp) <= _doubleClickTime
            && IsNear(point, _lastClickPoint);
        _lastClickTime = timestamp;
        _lastClickPoint = point;
        _pressedAt = point;

        // A plain click deselects; a double or triple click, or Shift+click, selects.
        _selectingClick = doubleClick || _shift;
        _lastSelection = _selectingClick ? timestamp : null;
    }

    public void LeftButtonUp(DrawingPoint point, long timestamp)
    {
        bool selected = _selectingClick || !IsNear(point, _pressedAt);
        _selectingClick = false;
        if (selected)
        {
            _lastSelection = timestamp; // a selecting click, or a drag
            SelectionMade?.Invoke();
        }
    }

    public void Key(GestureKey key, ushort virtualKey, bool down, long timestamp)
    {
        switch (key)
        {
            case GestureKey.Shift:
                _shift = down;
                return;
            case GestureKey.Control:
                _control = down;
                return;
            case GestureKey.Alt:
                _alt = down;
                return;
        }

        bool selects = down
            && ((virtualKey == VK_A && _control && !_shift && !_alt)
                || (_shift && virtualKey is >= VK_LEFT and <= VK_DOWN));
        if (selects)
        {
            _lastSelection = timestamp;
            SelectionMade?.Invoke();
        }
    }

    private static bool IsNear(DrawingPoint a, DrawingPoint b) =>
        Math.Abs(a.X - b.X) <= Slop && Math.Abs(a.Y - b.Y) <= Slop;
}
