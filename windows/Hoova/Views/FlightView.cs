using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Hoova.Views;

/// <summary>
/// Hoova's flights, in a transparent window of the engine, above everything, which lets the clicks through. The view only
/// draws; the engine gives the points in the view's coordinates (effective pixels), relative to the top left of its window.
/// <list type="bullet">
/// <item>The flight of the end of the welcome (SetupFlight in SetupWindow.swift): « Done », and Hoova flies from the welcome
/// to its icon in the notification area, in an arc, shrinking to the size of the icon, then melts into it (0.8 s). The
/// window covers <see cref="Area"/>.</item>
/// <item>The flight between two cards (Flight.swift): its final awakening flies from the card the word comes from to the card
/// of Hoova on Hoova, in an arc a little above them, floating, and leaves reflections behind that fade (0.6 s). The window
/// covers <see cref="AreaBetween"/>.</item>
/// </list>
/// Interface thread only.
/// </summary>
internal sealed partial class FlightView : UserControl
{
    internal static readonly TimeSpan Duration = TimeSpan.FromSeconds(0.8);

    /// <summary>The flight between two cards: the Hoova of the new card shows at its end (CardView.FlightTime).</summary>
    internal static readonly TimeSpan BetweenCards = TimeSpan.FromSeconds(CardView.FlightTime);

    private readonly Canvas _sky = new();

    /// <summary>Hoova, then the three reflections it leaves behind between two cards.</summary>
    private readonly (MascotView View, ScaleTransform Size)[] _hoovas = [Hoova(), Hoova(), Hoova(), Hoova()];
    private readonly Stopwatch _clock = new();
    private Point _from;
    private Point _to;
    private Point _control;
    private double _side;
    private double _toSide;
    private bool _cards;
    private TimeSpan _duration;
    private Action? _landed;
    private bool _flying;

    public FlightView()
    {
        IsHitTestVisible = false;
        IsTabStop = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);

        // The reflections behind, Hoova in front.
        for (int i = _hoovas.Length - 1; i >= 0; i--)
        {
            _sky.Children.Add(_hoovas[i].View);
        }

        Content = _sky;
        Unloaded += (_, _) => Stop();
    }

    /// <summary>
    /// The room the flight of the end needs, in the coordinates of its points (on the screen, for instance): the arc, Hoova
    /// at the start, and 50 more around. The window of the flight covers it; the points given to <see cref="Fly"/> are then
    /// relative to its top left.
    /// </summary>
    internal static Rect Area(Point from, double side, Point to)
    {
        Point control = Control(from, to, 60);
        double left = Math.Min(Math.Min(from.X - (side / 2), to.X), control.X) - 50;
        double top = Math.Min(Math.Min(from.Y - (side / 2), to.Y), control.Y) - 50;
        double right = Math.Max(Math.Max(from.X + (side / 2), to.X), control.X) + 50;
        double bottom = Math.Max(Math.Max(from.Y + (side / 2), to.Y), control.Y) + 50;
        return new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// The room the flight between two cards needs, in the coordinates of its points: from one center to the other, up to the
    /// top of the arc, and the side of Hoova around (CardView.AuraSide).
    /// </summary>
    internal static Rect AreaBetween(Point from, Point to, double side)
    {
        double top = Control(from, to, 40).Y - side;
        double left = Math.Min(from.X, to.X) - side;
        double right = Math.Max(from.X, to.X) + side;
        double bottom = Math.Max(from.Y, to.Y) + side;
        return new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// The flight of the end: from <paramref name="from"/>, the center of Hoova <paramref name="side"/> wide in the welcome, to
    /// <paramref name="to"/>, the center of the icon <paramref name="toSide"/> wide. <paramref name="landed"/> comes once it
    /// has melted into the icon: the window can go. With animations off in Windows, it lands at once, without flying.
    /// </summary>
    internal void Fly(Point from, double side, Point to, double toSide, Action? landed = null) =>
        Start(from, to, side, toSide, cards: false, Duration, landed);

    /// <summary>
    /// The flight between two cards: from the center of Hoova on the card the word comes from to its center on the new card
    /// (CardView.MascotCenter, in this view's coordinates), <paramref name="side"/> wide (CardView.AuraSide).
    /// <paramref name="landed"/> comes when it lands: the window can go. With animations off, it lands at once.
    /// </summary>
    internal void FlyBetween(Point from, Point to, double side, Action? landed = null) =>
        Start(from, to, side, side, cards: true, BetweenCards, landed);

    /// <summary>The top of the arc: halfway, <paramref name="height"/> above the higher of the two points.</summary>
    private static Point Control(Point from, Point to, double height) => new((from.X + to.X) / 2, Math.Min(from.Y, to.Y) - height);

    private static (MascotView, ScaleTransform) Hoova()
    {
        var size = new ScaleTransform();
        return (new MascotView { Visibility = Visibility.Collapsed, RenderTransform = size }, size);
    }

    private void Start(Point from, Point to, double side, double toSide, bool cards, TimeSpan duration, Action? landed)
    {
        Stop();
        if (!new UISettings().AnimationsEnabled || side <= 0)
        {
            landed?.Invoke();
            return;
        }

        _from = from;
        _to = to;
        _control = Control(from, to, cards ? 40 : 60);
        _side = side;
        _toSide = toSide;
        _cards = cards;
        _duration = duration;
        _landed = landed;
        for (int i = 0; i < _hoovas.Length; i++)
        {
            (MascotView view, ScaleTransform size) = _hoovas[i];

            // Proud of the welcome, lavender; between two cards, its final awakening, floating in its aura.
            view.Width = view.Height = side;
            view.Mood = cards ? MascotMood.Happy : MascotMood.Proud;
            view.Awake = cards;
            view.AuraRoom = cards;
            view.Final = cards ? 1 : 0;
            view.Lift = cards ? 30 : 0;
            size.CenterX = size.CenterY = side / 2;
            size.ScaleX = size.ScaleY = 1;
            view.Visibility = i == 0 || cards ? Visibility.Visible : Visibility.Collapsed;
        }

        Move(0);
        _clock.Restart();
        _flying = true;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, object e)
    {
        double progress = Math.Clamp(_clock.Elapsed.TotalSeconds / _duration.TotalSeconds, 0, 1);
        Move(progress);
        if (progress >= 1)
        {
            Action? landed = _landed;
            Stop();
            landed?.Invoke();
        }
    }

    /// <summary>Where it is at this step of the flight (0 to 1): along the arc, speeding up then slowing down.</summary>
    private Point At(double progress)
    {
        double t = progress * progress * (3 - (2 * progress));
        double u = 1 - t;
        return new Point(
            (u * u * _from.X) + (2 * u * t * _control.X) + (t * t * _to.X),
            (u * u * _from.Y) + (2 * u * t * _control.Y) + (t * t * _to.Y));
    }

    private void Move(double progress)
    {
        double time = _clock.Elapsed.TotalSeconds;
        for (int i = 0; i < _hoovas.Length; i++)
        {
            (MascotView view, ScaleTransform size) = _hoovas[i];
            if (!_cards && i > 0)
            {
                continue;
            }

            // Between two cards, each reflection follows a little behind, fainter; at the end, they are gone.
            Point place = At(Math.Max(progress - (i * 0.08), 0));
            Canvas.SetLeft(view, place.X - (_side / 2));
            Canvas.SetTop(view, place.Y - (_side / 2));
            view.Time = time;
            if (_cards)
            {
                view.Opacity = i == 0 ? 1 : progress < 1 ? 0.22 / i : 0;
            }
            else
            {
                // From its size to the icon's, melting at the end.
                double t = progress * progress * (3 - (2 * progress));
                size.ScaleX = size.ScaleY = (_side + ((_toSide - _side) * t)) / _side;
                view.Opacity = progress < 0.85 ? 1 : (1 - progress) / 0.15;
            }
        }
    }

    private void Stop()
    {
        if (_flying)
        {
            CompositionTarget.Rendering -= OnRendering;
            _flying = false;
        }

        _clock.Reset();
        _landed = null;
        foreach ((MascotView view, _) in _hoovas)
        {
            view.Visibility = Visibility.Collapsed;
        }
    }
}
