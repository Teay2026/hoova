using System.Diagnostics;
using Hoova.Card;
using Hoova.Core;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;
using FontStyle = Windows.UI.Text.FontStyle;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Hoova.Views;

/// <summary>
/// The "Pastel doux" card of the pop-up, as on the Mac (Popup.swift), showing a <see cref="CardContent"/>: the title of the
/// page, the term and the source of its explanation, then the explanation, its words fading in as they arrive; or a message
/// in Hoova's voice. While the text is being read, bars hold its place. Hoova stands on the top edge, in one of three ways
/// drawn at random for each card: it reads, blinks, looks at the pointer, hops when the answer is sure, or takes two little
/// steps to read it. At the final awakening (<see cref="Level"/> 3), it floats above the edge in its aura. It reacts to the
/// mouse: hovered, it smiles; clicked, it hurts, throws sparkles (awakening) or lets its aura burst out (final awakening);
/// dragged, it shakes its head. The explanation is selected with the mouse, and gives the word under the pointer to explain
/// it in turn (<see cref="CaptureAt"/>). The view holds the transparent room the mascot needs around the card
/// (<see cref="Room"/>). Nothing moves while the card is hidden, nor when the animation effects of Windows are off.
/// Interface thread only. XAML needs the class to be public; its members stay internal, like <see cref="CardContent"/>.
/// </summary>
public sealed partial class CardView : UserControl
{
    /// <summary>The fade of the words as they arrive, in seconds.</summary>
    private const double Fade = 0.3;

    /// <summary>The width of the text in the card: 340, less its margins.</summary>
    private const double TextWidth = 310;

    /// <summary>The side of Hoova on the card, and of its view in the final awakening, larger for its aura and its floating.</summary>
    private const double Side = 28;
    internal const double AuraSide = Side * 760 / 480;

    /// <summary>The time of the flight from one card to the other: the Hoova of the new card shows at its end.</summary>
    internal const double FlightTime = 0.6;

    // Night on cream in light mode, cream on night in dark mode: the palette of the brand. The card is full, without
    // transparency (chosen on 27 November): the Mac lays its pastel at 92 % on the glass of macOS, which looks the same.
    private const uint Night = 0x22155B;
    private const uint Cream = 0xFBF8EE;
    private const uint MintColor = 0xC9F4DC;
    private const uint IrisColor = 0xB8A1EE;
    private const uint PeachColor = 0xFFC48C;

    private static readonly FontFamily Rounded = new("ms-appx:///Assets/Fonts/Nunito.ttf#Nunito");

    /// <summary>The sun of the flash of the aura.</summary>
    private static readonly Color SunColor = Hex(0xFFD84A);

    /// <summary>The center of its silhouette as it floats, in hoova.svg: where the aura bursts out from.</summary>
    private static readonly Point BurstCenter = new(511, 479);

    /// <summary>
    /// The sparkles of Hoova awakening: their direction (in degrees, up), their distance, their size, their color, and
    /// whether it is the ✳ star of the brand.
    /// </summary>
    private static readonly (double Angle, double Distance, double Size, Color Color, bool Star)[] SparkFlights =
    [
        (-165, 22, 8, MascotGeometry.Gold, true), (-138, 22, 6, Hex(MintColor), false), (-112, 19, 8, Hex(IrisColor), true),
        (-88, 18, 6, MascotGeometry.Gold, false), (-64, 19, 8, Hex(MintColor), true), (-40, 22, 6, Hex(IrisColor), false),
        (-15, 22, 7, MascotGeometry.Gold, true),
    ];

    private static readonly Palette LightPalette = new(
        Ink: Hex(Night), Secondary: 0.72, Base: Hex(Cream), Mint: Hex(MintColor, 0.95), Iris: Hex(IrisColor, 0.8),
        Peach: Hex(PeachColor, 0.6), Line: Hex(Night, 0.1), Bar: Hex(Night, 0.11), MintFill: Hex(MintColor),
        IrisFill: Hex(IrisColor), PeachFill: Hex(PeachColor), BadgeLine: Hex(Night, 0.1), Outline: Hex(Night, 0.22));

    private static readonly Palette DarkPalette = new(
        Ink: Hex(Cream), Secondary: 0.7, Base: Hex(Night), Mint: Hex(MintColor, 0.28), Iris: Hex(IrisColor, 0.38),
        Peach: Hex(PeachColor, 0.24), Line: Hex(Cream, 0.12), Bar: Hex(Cream, 0.16), MintFill: Hex(MintColor, 0.3),
        IrisFill: Hex(IrisColor, 0.32), PeachFill: Hex(PeachColor, 0.36), BadgeLine: Hex(Night, 0), Outline: Hex(Cream, 0.22));

    private readonly DispatcherQueueTimer _timer;
    private readonly Stopwatch _clock = new();
    private readonly List<Arrival> _arrivals = [];
    private readonly List<(SolidColorBrush Brush, double Time)> _fading = [];
    private readonly SolidColorBrush _ink = new();
    private readonly SolidColorBrush _secondary = new();
    private readonly SolidColorBrush _tertiary = new();
    private readonly SolidColorBrush _bar = new();
    private readonly RadialGradientBrush _mint = Blob(230);
    private readonly RadialGradientBrush _iris = Blob(210);
    private readonly RadialGradientBrush _peach = Blob(230);
    private readonly List<(Path Shape, CompositeTransform Place)> _sparks = [];
    private readonly (Ellipse Shape, RadialGradientBrush Brush) _flash = Glow();
    private readonly (Ellipse Mint, RadialGradientBrush MintBrush, Ellipse Gold, RadialGradientBrush GoldBrush, Ellipse Ring)[] _waves =
        [Wave(), Wave()];

    private Palette _palette = LightPalette;
    private CardContent _content = new(CardPhase.Reading);
    private CardPhase? _phase;
    private int _level = 1;
    private Way _way = Way.Standing;
    private bool _animations = true;
    private double _moonAge;
    private int _shown;
    private string _shownText = "";
    private double _phaseTime;
    private double? _answered;
    private double? _cheered;
    private Point? _pointer;
    private Point? _seatCenter;

    // Hoova and the mouse, and Hoova between two cards.
    private bool _hovering;
    private Touch _touch = Touch.None;
    private double _touchTime = double.NegativeInfinity;
    private double _squashFrom;
    private Point _pressedAt;
    private double? _burst;
    private Departure _departure = Departure.None;
    private double _departureTime;

    /// <summary>
    /// The window of the card has said it is visible since the card opened. It says so only a moment after it shows (0.4 s,
    /// measured by the engine): until then, the card is arriving, not hidden.
    /// </summary>
    private bool _seen;

    public CardView()
    {
        InitializeComponent();
        Term.FontFamily = BadgeLabel.FontFamily = MessageTitle.FontFamily = Rounded;
        MintLayer.Background = _mint;
        IrisLayer.Background = _iris;
        PeachLayer.Background = _peach;
        ContextStart.Foreground = ContextTitle.Foreground = ContextEnd.Foreground = MessageText.Foreground = _secondary;
        Term.Foreground = Body.Foreground = MessageTitle.Foreground = BadgeLabel.Foreground = Sparkle.Stroke = _ink;
        MessageDetail.Foreground = _tertiary;
        ContextBar.Fill = TermBar.Fill = TextBar.Fill = ShortTextBar.Fill = _bar;
        BuildSparks();
        BuildAuraBurst();

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1.0 / 30);
        _timer.Tick += OnTick;

        // Hoova is touched: hovered, it smiles; a click, and if one tries to move it.
        Seat.PointerEntered += (_, _) => Hover(true);
        Seat.PointerExited += (_, _) => Hover(false);
        Seat.PointerPressed += OnMascotPressed;
        Seat.PointerMoved += OnMascotMoved;
        Seat.PointerReleased += (_, e) =>
        {
            Seat.ReleasePointerCapture(e.Pointer);
            Touched(Touch.None);
        };
        Seat.PointerCaptureLost += (_, _) => Touched(Touch.None);

        Unloaded += (_, _) => _timer.Stop();
        ActualThemeChanged += (_, _) => ApplyTheme();
        Card.SizeChanged += (_, _) =>
        {
            PlaceBlobs();
            _seatCenter = null;
        };
        ApplyTheme();
    }

    private enum Way
    {
        /// <summary>It comes out from behind the card, and stays there: only the top of its head and its eyes show.</summary>
        Peeking,

        /// <summary>It stands on the edge; once the answer is there, it takes two little steps to read it.</summary>
        Stepping,

        /// <summary>It simply stands on the edge, at its place.</summary>
        Standing,
    }

    /// <summary>The mouse on Hoova: a click, then if one tries to move it.</summary>
    private enum Touch
    {
        None,
        Pressed,
        Refusing,
    }

    /// <summary>Hoova has gone to the other card: it slipped behind this one, or it flew.</summary>
    private enum Departure
    {
        None,
        Behind,
        Flight,
    }

    /// <summary>The transparent room around the card, in effective pixels: the window is the card plus this room.</summary>
    internal Thickness Room => Around.Padding;

    /// <summary>The card itself, within the view, in effective pixels.</summary>
    internal Rect CardBounds => new(Around.Padding.Left, Around.Padding.Top, Card.ActualWidth, Card.ActualHeight);

    /// <summary>
    /// The explanation, within the view, in effective pixels: the window takes the mouse there, to select the text, and lets
    /// it through elsewhere. Null without an explanation.
    /// </summary>
    internal Rect? TextBounds =>
        Body.Visibility == Visibility.Visible && Explanation.Visibility == Visibility.Visible && Body.ActualWidth > 0
            ? Body.TransformToVisual(this).TransformBounds(new Rect(0, 0, Body.ActualWidth, Body.ActualHeight))
            : null;

    /// <summary>Hoova on the edge, within the view, in effective pixels: the window takes the mouse there, to touch it.</summary>
    internal Rect MascotBounds => Seat.TransformToVisual(this).TransformBounds(new Rect(0, 0, Side, Side));

    /// <summary>
    /// The room above the card that Hoova, its sparkles and its aura need, within the view, in effective pixels: 80 wide,
    /// centered on Hoova (30 from the right edge of the card), from the top of the view down to the card. The window keeps
    /// it with the card, and lets the rest through.
    /// </summary>
    internal Rect MascotRoom => new(CardBounds.Right - 16 - (Side / 2) - 40, 0, 80, Around.Padding.Top);

    /// <summary>The center of Hoova, within the view, in effective pixels: where it flies from, or lands, between two cards.</summary>
    internal Point MascotCenter => Seat.TransformToVisual(this).TransformPoint(new Point(Side / 2, Side / 2));

    /// <summary>The gesture, as the messages say it.</summary>
    internal string Gesture { get; set; } = "Ctrl Ctrl";

    /// <summary>The explanations in a row: 1, Hoova; 2, Hoova awakening (mint, with a golden moon); 3, its final awakening.</summary>
    internal int Level
    {
        get => _level;
        set
        {
            _level = Math.Clamp(value, 1, 3);
            Mascot.Awake = _level >= 2;

            // Awake, the room of its sparkles and its aura above the card: what they draw goes up to 37 above it, and the
            // floating aura of the final awakening, at the top of its bob, to 39.
            Around.Padding = new Thickness(10, _level >= 2 ? 42 : 30, 10, 12);

            // Its final awakening floats in a larger view, around the same center, for its aura.
            double side = _level >= 3 ? AuraSide : Side;
            Mascot.Width = Mascot.Height = side;
            Mascot.Margin = new Thickness(-(side - Side) / 2);
            Mascot.AuraRoom = _level >= 3;
            MascotPlace.CenterX = side / 2;
            MascotPlace.CenterY = (side / 2) + (Side / 2);
            if (_level < 3)
            {
                Mascot.Final = 0;
                Mascot.Lift = 0;
            }
        }
    }

    /// <summary>
    /// This card reaches the final awakening (the third explanation in a row, the first time): Hoova transforms once out from
    /// behind the card. To set before <see cref="Open"/>.
    /// </summary>
    internal bool Awakening { get; set; }

    /// <summary>
    /// The card of Hoova on Hoova, opened from a word of the other card: Hoova comes out from behind it, a little pause after
    /// slipping behind the other one. To set before <see cref="Open"/>.
    /// </summary>
    internal bool Nested { get; set; }

    /// <summary>
    /// Hoova arrives by flight from the other card (both in the final awakening): it shows here once the flight lands
    /// (<see cref="FlightTime"/>). To set before <see cref="Open"/>.
    /// </summary>
    internal bool Flying { get; set; }

    /// <summary>A new card: Hoova arrives on it in one of its three ways, drawn at random.</summary>
    internal void Open(CardContent content)
    {
        _animations = new UISettings().AnimationsEnabled;
        _clock.Restart();
        _way = (Way)Random.Shared.Next(3);
        _moonAge = MascotGeometry.MoonAge(DateTimeOffset.Now);
        _phase = null;
        _shown = 0;
        _shownText = "";
        _answered = _cheered = null;
        _hovering = false;
        _touch = Touch.None;
        _touchTime = double.NegativeInfinity;
        _squashFrom = 0;
        _burst = null;
        _departure = Departure.None;
        _seen = XamlRoot is { IsHostVisible: true };
        _arrivals.Clear();
        _fading.Clear();
        BodyParagraph.Inlines.Clear();
        Apply(content);
        if (_animations)
        {
            _timer.Start();
        }
    }

    /// <summary>The card is hidden: nothing moves until the next <see cref="Open"/>. The window calls it as it hides the card.</summary>
    internal void Close()
    {
        _timer.Stop();
        _seen = false;
    }

    /// <summary>The same card, with what changed.</summary>
    internal void Update(CardContent content) => Apply(content);

    /// <summary>Where the pointer is, in effective pixels from the top left of the view: Hoova's eyes follow it.</summary>
    internal void LookAt(Point pointer) => _pointer = pointer;

    /// <summary>
    /// Hoova leaves this card for the other one, opened from one of its words: it slips behind this card (0.3 s), or it flies
    /// (<paramref name="flight"/>: the window of the flight shows it, and it is gone from here at once).
    /// </summary>
    internal void SendMascotAway(bool flight)
    {
        _departure = flight ? Departure.Flight : Departure.Behind;
        _departureTime = _clock.Elapsed.TotalSeconds;
        _hovering = false;
        Animate(_departureTime);
    }

    /// <summary>
    /// For a double Ctrl on the card itself (Hoova on Hoova): the selection made in the explanation when the point is on it,
    /// otherwise the word under the point. The point and the anchor of the word are in effective pixels from the top left
    /// of the view. The context is the explanation, and the title the term of the card: « Dans « taux directeur » ». Null
    /// elsewhere, and while the explanation is not there.
    /// </summary>
    internal Capture? CaptureAt(Point point)
    {
        if (TextBounds is not { } bounds || !bounds.Contains(point) || _shownText.Length == 0)
        {
            return null;
        }

        Point local = TransformToVisual(Body).TransformPoint(point);
        TextPointer at = Body.GetPositionFromPoint(local);

        // The selection, when the pointer is on it.
        string selected = Body.SelectedText.Trim();
        if (selected.Length > 0 && Body.SelectionStart is { } start && Body.SelectionEnd is { } end
            && at.Offset >= start.Offset && at.Offset <= end.Offset)
        {
            Rect first = start.GetCharacterRect(LogicalDirection.Forward);
            Rect last = end.GetCharacterRect(LogicalDirection.Backward);
            double right = Math.Abs(last.Y - first.Y) < first.Height / 2 ? last.X + last.Width : first.X + first.Width;
            return Captured(selected, new Rect(first.X, first.Y, Math.Max(right - first.X, 1), first.Height));
        }

        // The word under the pointer, found in the plain text of the runs.
        List<Run> runs = BodyParagraph.Inlines.OfType<Run>().ToList();
        int index = -1;
        int before = 0;
        foreach (Run run in runs)
        {
            int first = run.ContentStart.Offset;
            if (at.Offset >= first && at.Offset <= run.ContentEnd.Offset)
            {
                index = before + Math.Min(at.Offset - first, run.Text.Length);
                break;
            }

            before += run.Text.Length;
        }

        string text = string.Concat(runs.Select(run => run.Text));
        (int from, int to) = Word(text, index);
        if (index < 0 || to <= from || Span(runs, from, to) is not { } span)
        {
            return null;
        }

        // Only on the word itself, not beside it nor between two lines.
        var around = new Rect(span.X - 2, span.Y - 2, span.Width + 4, span.Height + 4);
        return around.Contains(local) ? Captured(text[from..to], span) : null;
    }

    /// <summary>Hoova awakening throws sparkles, the final awakening lets its aura burst out: at a click on it.</summary>
    internal void Burst()
    {
        if (_level >= 2 && _animations)
        {
            _burst = _clock.Elapsed.TotalSeconds;
        }
    }

    private Capture Captured(string term, Rect span)
    {
        Rect place = Body.TransformToVisual(this).TransformBounds(span);
        return new Capture(term, PlainText())
        {
            Title = _content.Term,
            Method = CaptureMethod.Popup,
            Anchor = new CaptureAnchor(place.X, place.Y, place.Width, place.Height),
        };
    }

    private string PlainText() => string.Concat(BodyParagraph.Inlines.OfType<Run>().Select(run => run.Text));

    private void Apply(CardContent content)
    {
        double now = _clock.Elapsed.TotalSeconds;
        _content = content;
        if (_phase != content.Phase)
        {
            _phase = content.Phase;
            _phaseTime = now;
        }

        bool message = content.Phase is CardPhase.WaitingModel or CardPhase.NothingFound or CardPhase.Blank or CardPhase.Failed
            || (content.Phase == CardPhase.Reading && content.LearningToRead);
        Explanation.Visibility = message ? Visibility.Collapsed : Visibility.Visible;
        Message.Visibility = message ? Visibility.Visible : Visibility.Collapsed;
        if (message)
        {
            ShowMessage(content);
        }
        else
        {
            ShowExplanation(content, now);
        }

        if (content.Phase == CardPhase.Done && content.Text.Length > 0)
        {
            _answered ??= now;

            // It hops when the answer is sure, but not when it goes to read it (its smile is enough), nor when it floats.
            if (!content.Uncertain && _way != Way.Stepping && _level < 3)
            {
                _cheered ??= now;
            }
        }

        Animate(now);
    }

    private void ShowExplanation(CardContent content, double now)
    {
        // The card opened at the second Ctrl: until the word is found, bars hold the place of each piece.
        bool reading = content.Phase == CardPhase.Reading && content.Term.Length == 0;
        bool titled = !string.IsNullOrEmpty(content.Title);
        ContextLine.Visibility = titled ? Visibility.Visible : Visibility.Collapsed;
        ContextBar.Visibility = !titled && reading ? Visibility.Visible : Visibility.Collapsed;
        if (titled)
        {
            ContextStart.Text = CardText.ContextStart;
            ContextTitle.Text = CardText.ContextGap + content.Title;
            ContextEnd.Text = CardText.ContextEnd;

            // A long title is cut, but its closing quote stays.
            var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
            ContextStart.Measure(any);
            ContextEnd.Measure(any);
            ContextTitle.MaxWidth = Math.Max(0, TextWidth - ContextStart.DesiredSize.Width - ContextEnd.DesiredSize.Width);
        }

        Term.Visibility = reading ? Visibility.Collapsed : Visibility.Visible;
        TermBar.Visibility = reading ? Visibility.Visible : Visibility.Collapsed;
        Term.Text = content.Term;
        ShowBadge(content);

        bool text = content.Text.Length > 0;
        Body.Visibility = text || content.Phase == CardPhase.Done ? Visibility.Visible : Visibility.Collapsed;
        TextBars.Visibility = Body.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (text)
        {
            ShowText(content.Text, now);
        }
        else if (content.Phase == CardPhase.Done)
        {
            _shownText = "";
            BodyParagraph.Inlines.Clear();
            BodyParagraph.Inlines.Add(new Run { Text = CardText.NoAnswer, Foreground = _secondary });
        }
    }

    /// <summary>The explanation, with the model's italic and bold. The words that just arrived fade in.</summary>
    private void ShowText(string text, double now)
    {
        // The same text, all arrived: it stays as it is, and so does its selection.
        _arrivals.RemoveAll(arrival => !_animations || now - arrival.Time >= Fade);
        if (text == _shownText && _arrivals.Count == 0 && _fading.Count == 0)
        {
            return;
        }

        List<StyledText> pieces = InlineMarkdown.Parse(text);
        int length = pieces.Sum(piece => piece.Text.Length);
        if (length > _shown && _animations)
        {
            _arrivals.Add(new Arrival(_shown, length, now));
        }

        _shown = length;
        _shownText = text;
        _fading.Clear();
        InlineCollection inlines = BodyParagraph.Inlines;
        inlines.Clear();
        int offset = 0;
        foreach (StyledText piece in pieces)
        {
            int end = offset + piece.Text.Length;
            int position = offset;
            while (position < end)
            {
                // A run for each part that arrived at its own time.
                Arrival? fading = null;
                int next = end;
                foreach (Arrival arrival in _arrivals)
                {
                    if (arrival.Start <= position && position < arrival.End)
                    {
                        fading = arrival;
                        next = Math.Min(next, arrival.End);
                    }
                    else if (arrival.Start > position)
                    {
                        next = Math.Min(next, arrival.Start);
                    }
                }

                Brush brush = _ink;
                if (fading is { } arrival1)
                {
                    var faded = new SolidColorBrush(WithAlpha(_palette.Ink, Faded(now - arrival1.Time)));
                    _fading.Add((faded, arrival1.Time));
                    brush = faded;
                }

                inlines.Add(new Run
                {
                    Text = piece.Text[(position - offset)..(next - offset)],
                    FontWeight = piece.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = piece.Italic ? FontStyle.Italic : FontStyle.Normal,
                    Foreground = brush,
                });
                position = next;
            }

            offset = end;
        }
    }

    private void ShowBadge(CardContent content)
    {
        if (content.Phase != CardPhase.Done || content.Source is not { } source)
        {
            Badge.Visibility = Visibility.Collapsed;
            return;
        }

        // The sparkle is "the touch of magic" of the brand kit: what the model wrote.
        (string label, Color? fill, bool sparkle) = content.Uncertain
            ? (CardText.Unsure, (Color?)_palette.PeachFill, true)
            : source switch
            {
                ExplanationSource.Document => (CardText.Document, (Color?)_palette.MintFill, false),
                ExplanationSource.Dictionary => (CardText.Dictionary, (Color?)_palette.IrisFill, false),
                _ => (CardText.Model, (Color?)null, true),
            };
        Badge.Visibility = Visibility.Visible;
        BadgeLabel.Text = label;
        Sparkle.Visibility = sparkle ? Visibility.Visible : Visibility.Collapsed;

        // Full badges in light mode, with a fine line, to stand out on the pastel.
        Badge.Background = fill is { } color ? new SolidColorBrush(color) : null;
        Badge.BorderBrush = new SolidColorBrush(fill is null ? _palette.Outline : _palette.BadgeLine);
    }

    private void ShowMessage(CardContent content)
    {
        (string title, string? text, string? detail) = content.Phase switch
        {
            CardPhase.WaitingModel => (CardText.WakingUp, (string?)CardText.FewSeconds, (string?)null),
            CardPhase.NothingFound => (CardText.NothingFound, (string?)CardText.HoverThen(Gesture), (string?)null),
            CardPhase.Blank => (CardText.Blank, (string?)CardText.ProtectedVideo, (string?)null),
            CardPhase.Failed => (CardText.Failed, (string?)CardText.TryAgain(Gesture), content.Failure),
            _ => (CardText.LearningToRead, (string?)null, (string?)null),
        };
        MessageTitle.Text = title;
        MessageText.Text = text ?? "";
        MessageText.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        MessageDetail.Text = detail ?? "";
        MessageDetail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Its face: it reads, then reacts to the answer and to its source.</summary>
    private static MascotMood Mood(CardContent content) => content.Phase switch
    {
        CardPhase.Reading or CardPhase.Writing => MascotMood.Reading,
        CardPhase.WaitingModel => MascotMood.Sleepy,
        CardPhase.NothingFound => MascotMood.Searching,
        CardPhase.Blank => MascotMood.Squinting,
        CardPhase.Failed => MascotMood.Lost,
        _ when content.Text.Length == 0 => MascotMood.Lost,
        _ when content.Uncertain => MascotMood.Doubtful,
        _ when content.Source is ExplanationSource.Document or ExplanationSource.Dictionary => MascotMood.Proud,
        _ => MascotMood.Happy,
    };

    /// <summary>
    /// Its face with the mouse: it smiles when hovered; Hoova hurts when clicked. Awake, it does not hurt: Hoova awakening is
    /// delighted (it throws sparkles), the final awakening lets its aura burst out.
    /// </summary>
    private MascotMood Expression(MascotMood mood, bool smiling) => _touch switch
    {
        Touch.Pressed => _level == 1 ? MascotMood.Hurt : _level == 2 ? MascotMood.Proud : mood,
        Touch.Refusing => _level == 1 ? MascotMood.Hurt : mood,
        _ => _hovering || smiling ? MascotMood.Proud : mood,
    };

    private void Hover(bool hovering)
    {
        _hovering = hovering && _departure == Departure.None;
        Animate(_clock.Elapsed.TotalSeconds);
    }

    private void OnMascotPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_departure != Departure.None)
        {
            return;
        }

        Seat.CapturePointer(e.Pointer);
        _pressedAt = e.GetCurrentPoint(this).Position;
        Touched(Touch.Pressed);
        Burst();
        e.Handled = true;
    }

    /// <summary>It does not move: as soon as one tries to take it away, it says no.</summary>
    private void OnMascotMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_touch != Touch.Pressed)
        {
            return;
        }

        Point now = e.GetCurrentPoint(this).Position;
        if (Math.Abs(now.X - _pressedAt.X) + Math.Abs(now.Y - _pressedAt.Y) > 3)
        {
            Touched(Touch.Refusing);
        }
    }

    private void Touched(Touch touch)
    {
        if (_touch == touch)
        {
            return;
        }

        double now = _clock.Elapsed.TotalSeconds;
        _squashFrom = Squash(now);
        _touchTime = now;
        _touch = touch;
        Animate(now);
    }

    /// <summary>A click: it shrinks a little, as if it hurt (a spring of 0.25 s), then stands again once released.</summary>
    private double Squash(double now)
    {
        double target = _touch == Touch.None ? 0 : 1;
        double t = Math.Clamp((now - _touchTime) / 0.25, 0, 1);
        return Between(_squashFrom, target, OutBack(t));
    }

    private void OnTick(DispatcherQueueTimer timer, object args)
    {
        // Hidden, nothing moves: the next card starts the clock again. A new card is not hidden before its window says it
        // is visible, a moment after it shows: it is arriving, and Hoova with it. Never seen after 3 s, it is hidden.
        if (XamlRoot is not { IsHostVisible: false })
        {
            _seen = true;
        }
        else if (_seen || _clock.Elapsed.TotalSeconds > 3)
        {
            timer.Stop();
            return;
        }

        Animate(_clock.Elapsed.TotalSeconds);
    }

    /// <summary>Where everything is at this time since the card opened, as the keyframes of the Mac.</summary>
    private void Animate(double now)
    {
        MascotMood mood = Mood(_content);
        bool floating = _level >= 3;
        bool working = _content.Phase is CardPhase.Reading or CardPhase.Writing;

        // Gone to the other card by flight, or arriving by flight: the window of the flight shows it meanwhile.
        bool away = _departure == Departure.Flight || (Flying && _animations && now < FlightTime);
        Mascot.Opacity = away ? 0 : 1;
        if (!_animations)
        {
            // Still: it is there, in its state.
            Mascot.Mood = Expression(mood, false);
            Mascot.MoonAge = _moonAge;
            Mascot.Look = default;
            Mascot.Openness = Mascot.MoonGlow = 1;
            Mascot.Step = 0;
            Mascot.Final = floating ? 1 : 0;
            Mascot.Lift = floating ? 30 : 0;
            MascotPlace.TranslateX = 0;
            MascotPlace.TranslateY = (_way == Way.Peeking && !floating ? 6 : 0) + (_departure == Departure.Behind ? 29 : 0);
            MascotPlace.ScaleX = MascotPlace.ScaleY = 1;
            MascotPlace.Rotation = 0;
            Sparks.Visibility = AuraBurst.Visibility = Visibility.Collapsed;
            return;
        }

        // It comes out from behind the card to its place in 0.4 s: a little (its head shows, peeking), or whole (standing on
        // the card of Hoova on Hoova, or the final awakening, which takes off). On the card of Hoova on Hoova, it first waits
        // to have left the other card. Peeking, it stays a little lower; gone to the other card, it slips behind.
        double hidden = floating ? (Flying ? 0 : 29) : _way == Way.Peeking ? 23 : Nested ? 29 : 0;
        double wait = Nested && !Flying ? 0.55 : 0.01;
        double rise = now < wait ? hidden : hidden * (1 - Ease((now - wait) / 0.4));
        rise += _way == Way.Peeking && !floating ? 6 : 0;
        if (_departure == Departure.Behind)
        {
            rise += 29 * EaseIn((now - _departureTime) / 0.3);
        }

        // The two little steps: once the answer is there, two steps to the left, a look at what is written, a smile
        // (unless the model doubts), then back to the pointer.
        double shift = 0;
        double step = 0;
        Point? glance = null;
        bool smiling = false;
        if (_answered is { } answered && _way == Way.Stepping && !floating)
        {
            double t = now - answered - 0.3;
            shift = -8 * Math.Clamp(t / 0.46, 0, 1);
            step = Steps(t);
            glance = t is >= 0.6 and < 1.8 ? new Point(-6, 14) : null;
            smiling = t is >= 1.8 and < 2.7 && !_content.Uncertain;
        }

        // A click squashes it; dragged, it shakes its head.
        double squash = Squash(now);
        (double lift, double hop) = Hop(_cheered is { } cheered ? now - cheered : -1);
        MascotPlace.TranslateX = shift;
        MascotPlace.TranslateY = rise + lift;
        MascotPlace.ScaleX = (2 - hop) * (1 + (0.05 * squash));
        MascotPlace.ScaleY = hop * (1 - (0.08 * squash));
        MascotPlace.Rotation = _touch == Touch.Refusing ? 8 * Math.Sin(now * 6 * Math.PI) : 0;
        Mascot.Step = step;
        MascotMood face = Expression(mood, smiling);
        Mascot.Mood = face;

        if (floating)
        {
            Float(now, working);
        }
        else if (face == MascotMood.Sleepy)
        {
            // As the model wakes up, its moon fills from crescent to full, like a progress bar: about 1.4 s, then it waits,
            // almost full.
            double t = now - _phaseTime;
            double fill = t < 1.4 ? 0.9 * Ease(t / 1.4) : Math.Min(0.98, 0.9 + (0.08 * (t - 1.4) / 4));
            Mascot.MoonAge = 0.04 + (0.46 * fill);
            Mascot.Look = default;
            Mascot.Openness = Mascot.MoonGlow = 1;
        }
        else
        {
            // A cycle of 3.2 s: its eyes go back and forth on the text (or follow the pointer), it blinks once, and its moon
            // breathes while it works.
            double cycle = now % 3.2;
            (Point center, double swing) = face switch
            {
                MascotMood.Reading => (new Point(-2, 14), 8.0),
                MascotMood.Searching => (new Point(0, -4), 16.0),
                _ => (default(Point), 0.0),
            };
            Mascot.MoonAge = _moonAge;
            Mascot.Look = swing == 0 ? glance ?? LookAtPointer() : new Point(center.X + (swing * Swing(cycle)), center.Y);
            Mascot.Openness = Blink(cycle);
            Mascot.MoonGlow = working ? Breath(cycle) : 1;
        }

        AnimateBursts(now);
        for (int i = _fading.Count - 1; i >= 0; i--)
        {
            (SolidColorBrush brush, double time) = _fading[i];
            brush.Color = WithAlpha(_palette.Ink, Faded(now - time));
            if (now - time >= Fade)
            {
                _fading.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// The final awakening: the first time, it transforms once out from behind the card (its eyes light up, its mouth fades,
    /// the ring forms, the flame lights up); then it takes off just above the edge and floats, its aura wavering and its
    /// eyes pulsing. Its eyes go to the text while it works, then follow the pointer.
    /// </summary>
    private void Float(double now, bool working)
    {
        double wait = Nested && !Flying ? 0.55 : 0.01;
        double final = 1;
        if (Awakening)
        {
            double start = wait + 0.85;
            final = now < start ? 0 : Ease((now - start) / 0.5);
        }

        double from = Flying ? 30 : 0;
        double takeOff = Flying ? 0.01 : wait + (Awakening ? 1.15 : 0.65);
        double lift = now < takeOff ? from : Between(from, 30, Ease((now - takeOff) / 0.6));

        // It goes up and down a little while it floats, the less so the closer it is to the edge.
        double bob = 6 * Math.Sin(2 * Math.PI * now / 2.5) * lift / 30;
        Mascot.Final = final;
        Mascot.Lift = lift + bob;
        Mascot.Time = now;
        Mascot.Look = working ? new Point(-2, 12) : LookAtPointer();
        Mascot.Openness = Mascot.MoonGlow = 1;
    }

    /// <summary>Its eyes toward the pointer, without leaving its face: the farther the pointer, the farther they go.</summary>
    private Point LookAtPointer()
    {
        if (_pointer is not { } pointer)
        {
            return default;
        }

        _seatCenter ??= Seat.TransformToVisual(this).TransformPoint(new Point(Side / 2, Side / 2));
        double dx = pointer.X - _seatCenter.Value.X;
        double dy = pointer.Y - _seatCenter.Value.Y;
        double distance = Math.Max(Math.Sqrt((dx * dx) + (dy * dy)), 1);
        double reach = Math.Min(distance / 120, 1);
        return new Point(dx / distance * 12 * reach, dy / distance * 9 * reach);
    }

    /// <summary>The sparkles (0.7 s) and the aura that bursts out (0.9 s), after a click.</summary>
    private void AnimateBursts(double now)
    {
        double elapsed = _burst is { } burst ? now - burst : double.PositiveInfinity;
        bool sparks = _level == 2 && elapsed < 0.7;
        bool aura = _level >= 3 && elapsed < 0.9;
        Sparks.Visibility = sparks ? Visibility.Visible : Visibility.Collapsed;
        AuraBurst.Visibility = aura ? Visibility.Visible : Visibility.Collapsed;
        if (sparks)
        {
            // They shoot out fast, then slow down; they grow, then shrink as they fade.
            double progress = elapsed / 0.7;
            for (int i = 0; i < _sparks.Count; i++)
            {
                (Path shape, CompositeTransform place) = _sparks[i];
                (double angle, double distance, _, _, _) = SparkFlights[i];
                double reach = distance * (1 - Math.Pow(1 - progress, 3));
                double radians = angle * Math.PI / 180;
                place.TranslateX = 45 + (Math.Cos(radians) * reach);
                place.TranslateY = 45 + (Math.Sin(radians) * reach);
                double grow = progress < 0.3 ? 0.5 + (progress * 2) : 1.1 - (progress - 0.3);
                place.ScaleX = place.ScaleY = grow;
                shape.Opacity = progress < 0.6 ? 1 : (1 - progress) / 0.4;
            }
        }

        if (aura)
        {
            // A flash, close to its body; then its silhouette, in mint and in gold, widens outward in two waves, mostly to the
            // sides, and fades.
            double progress = elapsed / 0.9;
            (Ellipse flash, RadialGradientBrush flashBrush) = _flash;
            flash.Visibility = progress < 0.3 ? Visibility.Visible : Visibility.Collapsed;
            if (progress < 0.3)
            {
                Grown(flash, flashBrush, 0.1 + progress, 14, SunColor, 1 - (progress / 0.3));
            }

            (double Delay, double Strength)[] waves = [(0, 1), (0.25, 0.75)];
            for (int i = 0; i < _waves.Length; i++)
            {
                (Ellipse mint, RadialGradientBrush mintBrush, Ellipse gold, RadialGradientBrush goldBrush, Ellipse ring) = _waves[i];
                double wave = Math.Clamp((progress - waves[i].Delay) / (1 - waves[i].Delay), 0, 1);
                bool on = wave is > 0 and < 1;
                mint.Visibility = gold.Visibility = ring.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (!on)
                {
                    continue;
                }

                double fade = (1 - wave) * waves[i].Strength;
                Grown(mint, mintBrush, wave, 18, MascotGeometry.Mint.Body, fade);
                Grown(gold, goldBrush, 0.7 * wave, 10, MascotGeometry.Gold, fade * 0.75);
                (double radiusX, double radiusY) = Grow(0.85 * wave);
                ring.Width = 2 * radiusX;
                ring.Height = 2 * radiusY;
                Canvas.SetLeft(ring, BurstCenter.X - radiusX);
                Canvas.SetTop(ring, BurstCenter.Y - radiusY);
                ring.Opacity = fade;
            }
        }
    }

    /// <summary>Its silhouette grown by <paramref name="amount"/>, mostly to the sides (above, the window stops soon).</summary>
    private static (double RadiusX, double RadiusY) Grow(double amount) =>
        (174.6 * (1 + (1.6 * amount)), 214.6 * (1 + (0.5 * amount)));

    /// <summary>The grown silhouette, blurred: a soft oval of light (XAML has no blur; at this size it looks the same).</summary>
    private static void Grown(Ellipse shape, RadialGradientBrush brush, double amount, double blur, Color color, double alpha)
    {
        (double radiusX, double radiusY) = Grow(amount);
        Color full = WithAlpha(color, alpha);
        shape.Width = 2 * (radiusX + blur);
        shape.Height = 2 * (radiusY + blur);
        Canvas.SetLeft(shape, BurstCenter.X - radiusX - blur);
        Canvas.SetTop(shape, BurstCenter.Y - radiusY - blur);
        brush.GradientStops[0].Color = full;
        brush.GradientStops[1].Color = full;
        brush.GradientStops[1].Offset = Math.Clamp(1 - (2 * blur / (radiusX + blur)), 0, 0.99);
        brush.GradientStops[2].Color = WithAlpha(color, 0);
    }

    /// <summary>The seven sparkles: ✳ stars of the brand, and four-pointed twinkles.</summary>
    private void BuildSparks()
    {
        foreach ((_, _, double size, Color color, bool star) in SparkFlights)
        {
            double r = size / 2;
            double d = r * 0.7071;
            double w = r * 0.3;
            string data = star
                ? Invariant($"M{-r},0 L{r},0 M{-d},{-d} L{d},{d} M0,{-r} L0,{r} M{d},{-d} L{-d},{d}")
                : Invariant($"M0,{-r} Q{w},{-w} {r},0 Q{w},{w} 0,{r} Q{-w},{w} {-r},0 Q{-w},{-w} 0,{-r} Z");
            var place = new CompositeTransform();
            var shape = new Path { Data = SvgPath.Parse(data), RenderTransform = place };
            if (star)
            {
                shape.Stroke = new SolidColorBrush(color);
                shape.StrokeThickness = 1.6;
                shape.StrokeStartLineCap = shape.StrokeEndLineCap = PenLineCap.Round;
            }
            else
            {
                shape.Fill = new SolidColorBrush(color);
            }

            Sparks.Children.Add(shape);
            _sparks.Add((shape, place));
        }
    }

    /// <summary>The aura that bursts out: drawn in hoova.svg, in a frame 170 points larger than the final awakening's.</summary>
    private void BuildAuraBurst()
    {
        Rect frame = MascotView.AuraFrame;
        double scale = AuraBurst.Width / (frame.Width + 340);
        var figure = new Canvas
        {
            RenderTransform = new CompositeTransform
            {
                ScaleX = scale,
                ScaleY = scale,
                TranslateX = -(frame.X - 170) * scale,
                TranslateY = -(frame.Y - 170) * scale,
            },
        };
        foreach ((Ellipse mint, _, Ellipse gold, _, Ellipse ring) in _waves)
        {
            figure.Children.Add(mint);
            figure.Children.Add(gold);
            figure.Children.Add(ring);
        }

        figure.Children.Add(_flash.Shape);
        AuraBurst.Children.Add(figure);
    }

    private static (Ellipse, RadialGradientBrush) Glow()
    {
        RadialGradientBrush brush = Soft();
        return (new Ellipse { Fill = brush, Visibility = Visibility.Collapsed }, brush);
    }

    private static (Ellipse, RadialGradientBrush, Ellipse, RadialGradientBrush, Ellipse) Wave()
    {
        RadialGradientBrush mint = Soft();
        RadialGradientBrush gold = Soft();
        var ring = new Ellipse { Stroke = new SolidColorBrush(MascotGeometry.Gold), StrokeThickness = 20, Visibility = Visibility.Collapsed };
        return (new Ellipse { Fill = mint, Visibility = Visibility.Collapsed }, mint, new Ellipse { Fill = gold, Visibility = Visibility.Collapsed }, gold, ring);
    }

    /// <summary>A radial light of three stops: full, full, then nothing at its edge.</summary>
    private static RadialGradientBrush Soft()
    {
        var brush = new RadialGradientBrush { FallbackColor = Colors.Transparent };
        brush.GradientStops.Add(new GradientStop { Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Offset = 0.5 });
        brush.GradientStops.Add(new GradientStop { Offset = 1 });
        return brush;
    }

    private void ApplyTheme()
    {
        _palette = ActualTheme == ElementTheme.Dark ? DarkPalette : LightPalette;
        _ink.Color = _palette.Ink;
        _secondary.Color = WithAlpha(_palette.Ink, _palette.Secondary);
        _tertiary.Color = WithAlpha(_palette.Ink, 0.5);
        _bar.Color = _palette.Bar;
        BaseLayer.Background = new SolidColorBrush(_palette.Base);
        PeachLayer.BorderBrush = new SolidColorBrush(_palette.Line);
        Tint(_mint, _palette.Mint);
        Tint(_iris, _palette.Iris);
        Tint(_peach, _palette.Peach);

        // The selection of the explanation, in Hoova's violet.
        Body.SelectionHighlightColor = new SolidColorBrush(Hex(IrisColor, ActualTheme == ElementTheme.Dark ? 0.5 : 0.45));
        ShowBadge(_content);
    }

    /// <summary>Mint at the top left, lavender at the top right, peach under the bottom: their centers follow the card.</summary>
    private void PlaceBlobs()
    {
        double width = Card.ActualWidth;
        double height = Card.ActualHeight;
        _mint.Center = _mint.GradientOrigin = new Point(0, 0);
        _iris.Center = _iris.GradientOrigin = new Point(width, 0.1 * height);
        _peach.Center = _peach.GradientOrigin = new Point(0.6 * width, 1.2 * height);
    }

    /// <summary>The word around a place in the text: letters, digits, hyphens and apostrophes.</summary>
    private static (int From, int To) Word(string text, int index)
    {
        if (index < 0)
        {
            return (0, 0);
        }

        index = Math.Clamp(index, 0, text.Length);
        if (index >= text.Length || !IsWordCharacter(text[index]))
        {
            if (index == 0 || !IsWordCharacter(text[index - 1]))
            {
                return (index, index);
            }

            index--;
        }

        int from = index;
        int to = index;
        while (from > 0 && IsWordCharacter(text[from - 1]))
        {
            from--;
        }

        while (to < text.Length && IsWordCharacter(text[to]))
        {
            to++;
        }

        return (from, to);
    }

    private static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character) || character == '-' || character == (char)0x27 || character == (char)0x2019;

    /// <summary>The rectangle of the characters [from, to) of the plain text, in the coordinates of the text; null before its layout.</summary>
    private static Rect? Span(List<Run> runs, int from, int to)
    {
        TextPointer? Pointer(int position, LogicalDirection direction)
        {
            int before = 0;
            foreach (Run run in runs)
            {
                int length = run.Text.Length;
                if (position < before + length || (position == before + length && direction == LogicalDirection.Backward))
                {
                    return run.ContentStart.GetPositionAtOffset(position - before, direction);
                }

                before += length;
            }

            return null;
        }

        if (Pointer(from, LogicalDirection.Forward) is not { } start || Pointer(to, LogicalDirection.Backward) is not { } end)
        {
            return null;
        }

        Rect first = start.GetCharacterRect(LogicalDirection.Forward);
        Rect last = end.GetCharacterRect(LogicalDirection.Backward);
        if (first.Height <= 0)
        {
            return null;
        }

        // On one line, up to the end of the last character; across two lines, the first one only.
        double right = Math.Abs(last.Y - first.Y) < first.Height / 2 ? last.X + last.Width : first.X + first.Width;
        return new Rect(first.X, first.Y, Math.Max(right - first.X, 1), first.Height);
    }

    private static RadialGradientBrush Blob(double radius) => new()
    {
        MappingMode = BrushMappingMode.Absolute,
        RadiusX = radius,
        RadiusY = radius,
        FallbackColor = Colors.Transparent,
    };

    private static void Tint(RadialGradientBrush blob, Color color)
    {
        blob.GradientStops.Clear();
        blob.GradientStops.Add(new GradientStop { Offset = 0, Color = color });
        blob.GradientStops.Add(new GradientStop { Offset = 1, Color = WithAlpha(color, 0) });
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private static double Faded(double elapsed) => Math.Clamp(elapsed / Fade, 0.1, 1);

    /// <summary>Ease in and out, as the cubic keyframes of the Mac.</summary>
    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow(-2 * t + 2, 3) / 2);
    }

    private static double EaseIn(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * t;
    }

    /// <summary>A spring with a little bounce, as the Mac's spring(duration: 0.25, bounce: 0.4).</summary>
    private static double OutBack(double t)
    {
        const double c1 = 1.70158;
        const double c3 = c1 + 1;
        return 1 + (c3 * Math.Pow(t - 1, 3)) + (c1 * Math.Pow(t - 1, 2));
    }

    private static double Between(double from, double to, double t) => from + ((to - from) * t);

    /// <summary>From one side to the other every 0.8 s, starting on the left: -1 to 1.</summary>
    private static double Swing(double cycle)
    {
        int segment = (int)(cycle / 0.8);
        double from = segment % 2 == 0 ? -1 : 1;
        return Between(from, -from, Ease((cycle - (segment * 0.8)) / 0.8));
    }

    /// <summary>Open, then a blink at the end of each cycle.</summary>
    private static double Blink(double cycle) => cycle switch
    {
        < 2.9 => 1,
        < 2.97 => Between(1, 0.1, (cycle - 2.9) / 0.07),
        < 3.08 => Between(0.1, 1, (cycle - 2.97) / 0.11),
        _ => 1,
    };

    /// <summary>The moon dims to 40 % and back, twice a cycle.</summary>
    private static double Breath(double cycle)
    {
        int segment = (int)(cycle / 0.8);
        double from = segment % 2 == 0 ? 1 : 0.4;
        return Between(from, segment % 2 == 0 ? 0.4 : 1, Ease((cycle - (segment * 0.8)) / 0.8));
    }

    /// <summary>Two little steps: the left foot, then the right one.</summary>
    private static double Steps(double t) => t switch
    {
        < 0 => 0,
        < 0.12 => Between(0, -1, Ease(t / 0.12)),
        < 0.34 => Between(-1, 1, Ease((t - 0.12) / 0.22)),
        < 0.46 => Between(1, 0, Ease((t - 0.34) / 0.12)),
        _ => 0,
    };

    /// <summary>The little hop of a sure answer: 3 up, squashed then stretched, and back.</summary>
    private static (double Lift, double Squash) Hop(double t)
    {
        if (t < 0)
        {
            return (0, 1);
        }

        if (t < 0.08)
        {
            return (0, Between(1, 0.94, Ease(t / 0.08)));
        }

        if (t < 0.24)
        {
            double u = Ease((t - 0.08) / 0.16);
            return (Between(0, -3, u), Between(0.94, 1.03, u));
        }

        if (t < 0.59)
        {
            double u = 1 - Math.Pow(1 - ((t - 0.24) / 0.35), 3);
            return (Between(-3, 0, u), Between(1.03, 1, u));
        }

        return (0, 1);
    }

    private static Color WithAlpha(Color color, double alpha) =>
        ColorHelper.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), color.R, color.G, color.B);

    private static Color Hex(uint hex, double alpha = 1) =>
        ColorHelper.FromArgb((byte)Math.Round(alpha * 255), (byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    private sealed record Palette(
        Color Ink, double Secondary, Color Base, Color Mint, Color Iris, Color Peach, Color Line, Color Bar,
        Color MintFill, Color IrisFill, Color PeachFill, Color BadgeLine, Color Outline);

    /// <summary>Characters of the explanation that arrived together, from <see cref="Start"/> to <see cref="End"/>.</summary>
    private readonly record struct Arrival(int Start, int End, double Time);
}
