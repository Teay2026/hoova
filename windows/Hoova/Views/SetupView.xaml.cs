using System.Diagnostics;
using Hoova.Core;
using Hoova.Gesture;
using Hoova.Setup;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using VirtualKey = Windows.System.VirtualKey;
using Windows.UI;
using Windows.UI.ViewManagement;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Hoova.Views;

/// <summary>
/// The welcome window, at the first launch (SetupWindow.swift on the Mac): « une nuit, une lune ». Four screens and four
/// moons (the user's choice, 28 November: « A, quatre écrans »): Hoova sleeps until the gesture wakes it up, then the
/// model, the language, and the trial on the sample sentences, with the real card. The night gets one of Hoova's colors
/// back at each step: mint at the awakening, lavender with the model, peach with the language, gold at the full moon.
/// The view draws the whole window, its title bar included: the sky goes up to the top, under the buttons of Windows. It
/// reads the state and acts only through <see cref="SetupState"/> and <see cref="ISetupActions"/>, and keeps for itself
/// what the Mac's SetupScene keeps: the taps on the first screen, the model picked, Hoova away while the card is open.
/// XAML needs the class to be public; its members stay internal. Interface thread only.
/// </summary>
public sealed partial class SetupView : UserControl
{
    /// <summary>The model picked on the model screen when it is an external one.</summary>
    private const string Remote = "remote";

    private static readonly FontFamily Rounded = new("ms-appx:///Assets/Fonts/Nunito.ttf#Nunito");
    private static readonly Color Night = Hex(0x22155B);
    private static readonly Color Cream = Hex(0xFBF8EE);
    private static readonly Color Mint = Hex(0xC9F4DC);
    private static readonly Color Iris = Hex(0xB8A1EE);
    private static readonly Color Purple = Hex(0x9276E8);
    private static readonly Color Peach = Hex(0xFFC48C);

    /// <summary>The four moons of the steps, from the crescent to the full moon.</summary>
    private static readonly double[] Phases = [0.2, 0.5, 0.75, 1];

    /// <summary>The stars, always the same: drawn once from a seed, as on the Mac, none behind the title and its sentence.</summary>
    private static readonly (double X, double Y, double Radius, double Opacity)[] StarField = MakeStars();

    private readonly DoubleTapDetector _taps = new();
    private readonly List<(MascotView View, Point? Gaze)> _live = [];
    private readonly List<(Path Sparkle, SkyColors Color)> _sparkles = [];

    private ISetupActions? _actions;
    private SetupState _state = new();
    private Palette _palette = new(false);
    private bool _animations = true;
    private bool _shown;

    /// <summary>The screen built: its step, and whether Hoova was awake on it.</summary>
    private (SetupStep Step, bool Awake)? _screen;

    /// <summary>The sky drawn: whether Hoova is awake, and the colors given back.</summary>
    private (bool Awake, SkyColors Colors)? _sky;

    // What the view keeps for itself, as SetupScene on the Mac.
    private int _lit;
    private bool _tapped;
    private bool _skipped;
    private bool _cardOpen;
    private DispatcherQueueTimer? _fade;
    private Point? _pointer;

    /// <summary>The Hoova of the screen: the flight of the end starts from it, and it hops at each good news.</summary>
    private FrameworkElement? _hoova;
    private TranslateTransform? _hop;
    private Button? _primary;

    public SetupView()
    {
        InitializeComponent();
        _taps.FirstTap += () =>
        {
            _tapped = true;
            Light(1);
            FadeSoon();
        };
        _taps.DoubleTap += () =>
        {
            _tapped = true;
            if (!Awake)
            {
                _skipped = false;
                _actions?.Wake();
            }
        };

        // The first screen sees its own keys, as on the Mac: each tap lights a key, the double tap wakes Hoova up.
        AddHandler(KeyDownEvent, new KeyEventHandler(OnKeyDown), true);
        AddHandler(KeyUpEvent, new KeyEventHandler(OnKeyUp), true);
        AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) =>
        {
            _taps.Interrupt();
            if (!Awake)
            {
                Light(0);
            }
        }), true);
        PointerMoved += (_, e) =>
        {
            _pointer = e.GetCurrentPoint(this).Position;
            Look();
            if (_card is { XamlRoot: not null } card)
            {
                card.LookAt(e.GetCurrentPoint(card).Position);
            }
        };
        PointerExited += (_, _) =>
        {
            _pointer = null;
            Look();
        };
        ActualThemeChanged += (_, _) =>
        {
            if (_shown)
            {
                Build();
            }
        };
    }

    /// <summary>The size of the window, its title bar included, in effective pixels.</summary>
    internal static Size WindowSize => new(600, 612);

    /// <summary>
    /// During the trial, the real card is on the screen: Hoova leaves the page while it is there (there is only ever one
    /// Hoova on the screen), then comes back with a hop. After an explanation, the card closed, it is the full moon.
    /// </summary>
    internal bool CardOpen
    {
        get => _cardOpen;
        set
        {
            if (_cardOpen == value)
            {
                return;
            }

            _cardOpen = value;
            if (_shown)
            {
                Refresh();
                if (!value)
                {
                    Hop();
                }
            }
        }
    }

    /// <summary>Where Hoova is in the view, in effective pixels: the flight of the end starts there. Null when none shows.</summary>
    internal Rect? HoovaBounds => _hoova is { ActualWidth: > 0 } hoova && hoova.XamlRoot is not null
        ? hoova.TransformToVisual(this).TransformBounds(new Rect(0, 0, hoova.ActualWidth, hoova.ActualHeight))
        : null;

    /// <summary>Hoova is awake: by the gesture or « Skip » on the first screen, or the welcome resumed further on.</summary>
    private bool Awake => _state.Awake || _state.Step != SetupStep.Welcome;

    /// <summary>An explanation showed during the trial and its card closed: the full moon, the gold comes back.</summary>
    private bool Celebrated => _state.TrialDone && !_cardOpen;

    /// <summary>The step, as one of the four screens and four moons.</summary>
    private int Index => _state.Step switch
    {
        SetupStep.Welcome => 0,
        SetupStep.Model => 1,
        SetupStep.Language => 2,
        _ => 3,
    };

    /// <summary>The first time the window opens, with what the welcome does.</summary>
    internal void Show(SetupState state, ISetupActions actions)
    {
        _actions = actions;
        _state = state;
        _taps.Trigger = state.TriggerKey;
        _animations = new UISettings().AnimationsEnabled;
        _shown = true;
        Build();
    }

    /// <summary>Each time something changes: the gesture, a download that moves, the trial.</summary>
    internal void Update(SetupState state)
    {
        bool wasAwake = Awake;
        bool wasReady = _state.ModelReady;
        _state = state;
        _taps.Trigger = state.TriggerKey;
        Record(state.Preparing);
        if (!_shown)
        {
            return;
        }

        if (_screen != (ScreenOf(state.Step), Awake))
        {
            BuildScreen();
        }
        else
        {
            Refresh();
        }

        if (!wasAwake && Awake && state.Step == SetupStep.Welcome)
        {
            // Woken up by the gesture: a shooting star. Then, once standing by the dot, a hop.
            if (!_skipped)
            {
                ShootingStar();
            }

            Hop(0.38);
        }
        else if (!wasReady && state.ModelReady)
        {
            Hop();
        }
    }

    /// <summary>
    /// During the trial, the word of the sample sentences under this point (effective pixels from the top left of the view),
    /// or the selection when the point is on it. The context is the sentence itself, without a title, and the anchor is
    /// the word, in effective pixels of the view too. Null elsewhere, and while the model is not ready.
    /// </summary>
    internal Capture? CaptureAt(Point point) => CaptureInBook(point);

    /// <summary>Everything again: the theme changed, or the window opens.</summary>
    private void Build()
    {
        _palette = new Palette(ActualTheme == ElementTheme.Dark);
        ColorControls();
        BuildSky();
        _sky = null;
        BuildScreen();
    }

    /// <summary>The screen of a step: « Done » keeps the trial's, from which Hoova flies away.</summary>
    private static SetupStep ScreenOf(SetupStep step) => step == SetupStep.Done ? SetupStep.Trial : step;

    private void BuildScreen()
    {
        _live.Clear();
        _hoova = null;
        _hop = null;
        _primary = null;
        ForgetScreen();
        _screen = (ScreenOf(_state.Step), Awake);
        Screen.Children.Clear();
        Screen.Children.Add(_state.Step switch
        {
            SetupStep.Welcome => WelcomePage(),
            SetupStep.Model => ModelPage(),
            SetupStep.Language => LanguagePage(),
            _ => TrialPage(),
        });
        BuildFooter();
        ApplySky();
        Look();

        // The keyboard on the main button (on « Skip » while Hoova sleeps): the window then sees the taps of the gesture.
        if ((_primary ?? Buttons.Children.OfType<Button>().LastOrDefault()) is { } first)
        {
            DispatcherQueue.TryEnqueue(() => first.Focus(FocusState.Programmatic));
        }
    }

    /// <summary>The same screen, with what changed.</summary>
    private void Refresh()
    {
        switch (_state.Step)
        {
            case SetupStep.Welcome:
                RefreshWelcome();
                break;
            case SetupStep.Model:
                RefreshModel(animated: true);
                break;
            case SetupStep.Language:
                RefreshLanguage();
                break;
            default:
                RefreshTrial();
                break;
        }

        RefreshMoons();
        ApplySky();
    }

    // The sky.

    private void BuildSky()
    {
        AwakeSky.Fill = Gradient(_palette.AwakeSky);
        AsleepSky.Fill = Gradient(_palette.AsleepSky);
        Glow(MintGlow, SkyColors.Mint, new Point(0, 0), 380, 0.74);
        Glow(IrisGlow, SkyColors.Lavender, new Point(600, 0), 380, 0.74);
        Glow(PeachGlow, SkyColors.Peach, new Point(330, 661), 440, 0.52);
        Glow(GoldGlow, SkyColors.Gold, new Point(492, 55), 230, 0.9);

        Stars.Children.Clear();
        var star = new SolidColorBrush(_palette.Star);
        foreach ((double x, double y, double radius, double opacity) in StarField)
        {
            var dot = new Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = star, Opacity = opacity };
            Canvas.SetLeft(dot, x - radius);
            Canvas.SetTop(dot, y - radius);
            Stars.Children.Add(dot);
        }

        // A star ✳ for each color given back, far from the text: on each side of the title, low in the middle, by the moon.
        Sparkles.Children.Clear();
        _sparkles.Clear();
        (SkyColors Color, Point At)[] sparkles =
        [
            (SkyColors.Mint, new Point(40, 112)), (SkyColors.Lavender, new Point(560, 112)), (SkyColors.Peach, new Point(330, 560)),
            (SkyColors.Gold, new Point(486, 70)),
        ];
        foreach ((SkyColors color, Point at) in sparkles)
        {
            var sparkle = new Path
            {
                Data = SvgPath.Parse("M0,6 L12,6 M1.76,1.76 L10.24,10.24 M6,0 L6,12 M10.24,1.76 L1.76,10.24"),
                Stroke = new SolidColorBrush(_palette.Sparkle(color)),
                StrokeThickness = 1.3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Opacity = 0,
            };
            Canvas.SetLeft(sparkle, at.X - 6);
            Canvas.SetTop(sparkle, at.Y - 6);
            Sparkles.Children.Add(sparkle);
            _sparkles.Add((sparkle, color));
        }
    }

    /// <summary>The colors given back so far, and the gray night until Hoova wakes up; each change opens in 1.1 s.</summary>
    private void ApplySky()
    {
        var colors = SkyColors.None;
        if (Awake)
        {
            colors |= SkyColors.Mint;
        }

        if (_state.Local is not null || _state.Remote is not null)
        {
            colors |= SkyColors.Lavender;
        }

        if (_state.Step >= SetupStep.Language)
        {
            colors |= SkyColors.Peach;
        }

        if (Celebrated)
        {
            colors |= SkyColors.Gold;
        }

        bool animated = _sky is not null && _animations;
        if (_sky == (Awake, colors))
        {
            return;
        }

        _sky = (Awake, colors);
        double time = animated ? 1.1 : 0;
        To(AsleepSky, "Opacity", Awake ? 0 : 1, time);
        To(Stars, "Opacity", _palette.Dark ? (Awake ? 1 : 0.4) : (Awake ? 0.45 : 0.2), time);
        foreach ((Rectangle glow, SkyColors color) in new[]
        {
            (MintGlow, SkyColors.Mint), (IrisGlow, SkyColors.Lavender), (PeachGlow, SkyColors.Peach), (GoldGlow, SkyColors.Gold),
        })
        {
            bool on = colors.HasFlag(color);
            To(glow, "Opacity", on ? 1 : 0, time);
            To(glow.RenderTransform, "ScaleX", on ? 1 : 0.7, time);
            To(glow.RenderTransform, "ScaleY", on ? 1 : 0.7, time);
        }

        foreach ((Path sparkle, SkyColors color) in _sparkles)
        {
            To(sparkle, "Opacity", colors.HasFlag(color) ? 1 : 0, time);
        }
    }

    /// <summary>
    /// Where each color comes from, as on the card « Pastel doux »: mint at the top left, lavender at the top right, peach
    /// at the bottom, and gold by the moon. A round light, flattened, that opens from 70 % of its size.
    /// </summary>
    private void Glow(Rectangle glow, SkyColors color, Point anchor, double radius, double squash)
    {
        Color light = _palette.Glow(color);
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = anchor,
            GradientOrigin = anchor,
            RadiusX = radius,
            RadiusY = radius * squash,
            FallbackColor = Colors.Transparent,
        };
        brush.GradientStops.Add(new GradientStop { Offset = 0, Color = light });
        brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Alpha(light, 0) });
        glow.Fill = brush;
        glow.RenderTransform = new ScaleTransform { CenterX = anchor.X, CenterY = anchor.Y, ScaleX = 0.7, ScaleY = 0.7 };
    }

    /// <summary>The shooting star of the awakening by the gesture: it crosses the top of the sky to the left, then fades.</summary>
    private void ShootingStar()
    {
        if (!_animations)
        {
            return;
        }

        Color head = _palette.Dark ? Cream : Purple;
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        brush.GradientStops.Add(new GradientStop { Offset = 0, Color = head });
        brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Alpha(head, 0) });
        var move = new TranslateTransform();
        var turns = new TransformGroup();
        turns.Children.Add(new RotateTransform { Angle = -18, CenterX = 48, CenterY = 1 });
        turns.Children.Add(move);
        var streak = new Rectangle { Width = 96, Height = 2, RadiusX = 1, RadiusY = 1, Fill = brush, Opacity = 0, RenderTransform = turns };
        Canvas.SetLeft(streak, 518 - 48);
        Canvas.SetTop(streak, 53 - 1);
        Streak.Children.Clear();
        Streak.Children.Add(streak);
        var smooth = new CubicEase { EasingMode = EasingMode.EaseInOut };
        To(move, "X", -280, 0.9, ease: smooth);
        To(move, "Y", 92, 0.9, ease: smooth);
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.12)), Value = 1 });
        fade.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.9)), Value = 0 });
        Storyboard.SetTarget(fade, streak);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var board = new Storyboard();
        board.Children.Add(fade);
        board.Begin();
    }

    private static (double, double, double, double)[] MakeStars()
    {
        // The generator of the Mac (NightSky in SetupWindow.swift), with its seed: the same 60 draws, the same sky.
        ulong seed = 11;
        double Next()
        {
            seed = unchecked((seed * 6_364_136_223_846_793_005UL) + 1_442_695_040_888_963_407UL);
            return (seed >> 11) / (double)(1UL << 53);
        }

        var title = new Rect(50, 128, 500, 90);
        var stars = new List<(double, double, double, double)>();
        for (int i = 0; i < 60; i++)
        {
            double x = Next() * 600;
            double y = Next() * 430;
            double radius = Next() < 0.12 ? 1.7 : (Next() * 0.9) + 0.5;
            double opacity = (Next() * 0.55) + 0.25;
            if (!(x >= title.X && x < title.X + title.Width && y >= title.Y && y < title.Y + title.Height))
            {
                stars.Add((x, y, radius, opacity));
            }
        }

        return [.. stars];
    }

    // The footer: the moons of the steps, and the buttons.

    private void BuildFooter()
    {
        Moons.Children.Clear();
        foreach (double phase in Phases)
        {
            Moons.Children.Add(new MoonProgressView(_palette.Ink) { Width = 15, Height = 15, Value = phase });
        }

        RefreshMoons();
        Buttons.Children.Clear();
        switch (_state.Step)
        {
            case SetupStep.Welcome:
                if (Awake)
                {
                    _primary = MoonButton(SetupText.Continue, primary: true, () => _actions?.Go(SetupStep.Model));
                    Buttons.Children.Add(_primary);
                }
                else
                {
                    Buttons.Children.Add(MoonButton(SetupText.Skip, primary: false, () =>
                    {
                        _skipped = true;
                        _actions?.Wake();
                    }));
                }

                break;
            case SetupStep.Model:
                Buttons.Children.Add(MoonButton(SetupText.Back, primary: false, () => _actions?.Go(SetupStep.Welcome)));
                _primary = MoonButton(SetupText.Continue, primary: true, ContinueFromModel);
                Buttons.Children.Add(_primary);
                RefreshModelButton();
                break;
            case SetupStep.Language:
                Buttons.Children.Add(MoonButton(SetupText.Back, primary: false, () => _actions?.Go(SetupStep.Model)));
                _primary = MoonButton(SetupText.Continue, primary: true, () => _actions?.Go(SetupStep.Trial));
                Buttons.Children.Add(_primary);
                break;
            default:
                Buttons.Children.Add(MoonButton(SetupText.Back, primary: false, () => _actions?.Go(SetupStep.Language)));
                _primary = MoonButton(SetupText.Done, primary: true, Finish);
                Buttons.Children.Add(_primary);
                break;
        }
    }

    /// <summary>The steps done are lit, from the new moon to the full moon; the last one turns gold at the full moon.</summary>
    private void RefreshMoons()
    {
        int lit = Awake ? Index + 1 : 0;
        for (int i = 0; i < Moons.Children.Count; i++)
        {
            var moon = (MoonProgressView)Moons.Children[i];
            moon.Outline = i >= lit;
            moon.Opacity = i < lit ? 1 : 0.35;
            moon.Color = i == Moons.Children.Count - 1 && Celebrated ? MascotGeometry.Gold : _palette.Ink;
        }

        AutomationProperties.SetName(Moons, SetupText.Step(Index + 1, Phases.Length));
    }

    /// <summary>The buttons of the welcome, in capsules: the main one is a piece of moon, the others are of glass.</summary>
    private Button MoonButton(string text, bool primary, Action click)
    {
        Color back = primary ? _palette.Main : _palette.Glass;
        Color ink = primary ? _palette.OnMain : _palette.Ink;
        var button = new Button
        {
            Content = text,
            Height = 30,
            MinWidth = 0,
            Padding = new Thickness(15, 0, 15, 1),
            CornerRadius = new CornerRadius(15),
            FontSize = 13,
            FontWeight = primary ? FontWeights.Medium : FontWeights.Normal,
            BorderThickness = new Thickness(primary ? 0 : 1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Restyle(button, "ButtonBackground", back, primary ? Alpha(back, 0.88) : _palette.Selected, Alpha(back, primary ? 0.75 : 0.5), back);
        Restyle(button, "ButtonForeground", ink, ink, ink, ink);
        Restyle(button, "ButtonBorderBrush", _palette.Line, _palette.Line, _palette.Line, _palette.Line);
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.4;
        button.Click += (_, _) => click();
        return button;
    }

    // Hoova alive on the screen.

    /// <summary>A Hoova of the screen: its eyes follow the pointer, or look at <paramref name="gaze"/> (in points of hoova.svg).</summary>
    private void Live(MascotView view, Point? gaze = null)
    {
        AutomationProperties.SetAccessibilityView(view, AccessibilityView.Raw);
        _live.Add((view, gaze));
    }

    /// <summary>The Hoova of the screen, for the flight of the end and the hops.</summary>
    private void SetHoova(FrameworkElement hoova, TranslateTransform hop)
    {
        _hoova = hoova;
        _hop = hop;
    }

    /// <summary>Its eyes toward the pointer, without leaving the face: the further it is, the further they go (as in the card).</summary>
    private void Look()
    {
        for (int i = 0; i < _live.Count; i++)
        {
            (MascotView view, Point? gaze) = _live[i];
            if (gaze is { } fixedGaze && !Celebrated)
            {
                view.Look = fixedGaze;
                continue;
            }

            if (_pointer is not { } pointer || view.ActualWidth <= 0 || view.XamlRoot is null)
            {
                view.Look = default;
                continue;
            }

            Point center = view.TransformToVisual(this).TransformPoint(new Point(view.ActualWidth / 2, view.ActualHeight / 2));
            double dx = pointer.X - center.X;
            double dy = pointer.Y - center.Y;
            double distance = Math.Max(Math.Sqrt((dx * dx) + (dy * dy)), 1);
            double reach = Math.Min(distance / 120, 1);
            view.Look = new Point(dx / distance * 12 * reach, dy / distance * 9 * reach);
        }
    }

    /// <summary>A good news: a little hop, unless animations are off in Windows.</summary>
    private void Hop(double delay = 0)
    {
        if (!_animations || _hop is not { } hop)
        {
            return;
        }

        var up = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(delay) };
        up.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.15)),
            Value = -3,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        up.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.35)),
            Value = 0,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        });
        Storyboard.SetTarget(up, hop);
        Storyboard.SetTargetProperty(up, "Y");
        var board = new Storyboard();
        board.Children.Add(up);
        board.Begin();
    }

    // The keys of the first screen.

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Awake || _state.Step != SetupStep.Welcome)
        {
            return;
        }

        (GestureKey key, bool right) = Key(e);
        _taps.KeyDown(key, right, Stopwatch.GetTimestamp());
        if (key == GestureKey.Other)
        {
            Light(0);
        }
        else if (IsTrigger(key, right) && !e.KeyStatus.WasKeyDown)
        {
            Light(1);
        }
    }

    private void OnKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (Awake || _state.Step != SetupStep.Welcome)
        {
            return;
        }

        (GestureKey key, bool right) = Key(e);
        _tapped = false;
        _taps.KeyUp(key, right, Stopwatch.GetTimestamp());
        if (!_tapped && IsTrigger(key, right))
        {
            Light(0); // held too long, or with another key: not the gesture
        }
    }

    private static (GestureKey Key, bool Right) Key(KeyRoutedEventArgs e) => e.Key switch
    {
        VirtualKey.Control or VirtualKey.LeftControl => (GestureKey.Control, e.KeyStatus.IsExtendedKey),
        VirtualKey.RightControl => (GestureKey.Control, true),
        VirtualKey.Shift or VirtualKey.LeftShift => (GestureKey.Shift, e.KeyStatus.ScanCode == 0x36),
        VirtualKey.RightShift => (GestureKey.Shift, true),
        VirtualKey.Menu or VirtualKey.LeftMenu => (GestureKey.Alt, e.KeyStatus.IsExtendedKey),
        VirtualKey.RightMenu => (GestureKey.Alt, true),
        VirtualKey.LeftWindows => (GestureKey.Windows, false),
        VirtualKey.RightWindows => (GestureKey.Windows, true),
        _ => (GestureKey.Other, false),
    };

    /// <summary>The key of the gesture, as DoubleTapDetector reads it.</summary>
    private bool IsTrigger(GestureKey key, bool right) => _state.TriggerKey switch
    {
        TriggerKey.LeftControl => key == GestureKey.Control && !right,
        TriggerKey.RightControl => key == GestureKey.Control && right,
        TriggerKey.Shift => key == GestureKey.Shift,
        _ => key == GestureKey.Control,
    };

    /// <summary>Lights the keys of the first screen: one per tap.</summary>
    private void Light(int keys)
    {
        _lit = keys;
        if (keys != 1)
        {
            _fade?.Stop();
        }

        RefreshKeycaps();
    }

    /// <summary>Without a second tap, the lit key goes out.</summary>
    private void FadeSoon()
    {
        if (_fade is null)
        {
            _fade = DispatcherQueue.CreateTimer();
            _fade.Interval = TimeSpan.FromMilliseconds(700);
            _fade.IsRepeating = false;
            _fade.Tick += (_, _) =>
            {
                if (!Awake)
                {
                    Light(0);
                }
            };
        }

        _fade.Stop();
        _fade.Start();
    }

    // Small pieces.

    /// <summary>The title of a screen, in Nunito.</summary>
    private TextBlock Title(string text, double size = 23)
    {
        var title = new TextBlock
        {
            Text = text,
            FontFamily = Rounded,
            FontWeight = FontWeights.Bold,
            FontSize = size,
            Foreground = Brush(_palette.Ink),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        return title;
    }

    private TextBlock Subtitle(string text) => new()
    {
        Text = text,
        FontSize = 13,
        Foreground = Brush(_palette.Secondary),
        HorizontalAlignment = HorizontalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 470,
        MinHeight = 36,
        Margin = new Thickness(0, 4, 0, 0),
    };

    /// <summary>A line in italics, under what it speaks of.</summary>
    private TextBlock Hint(string text, double top) => new()
    {
        Text = text,
        FontSize = 12.5,
        FontStyle = Windows.UI.Text.FontStyle.Italic,
        Foreground = Brush(_palette.Secondary),
        HorizontalAlignment = HorizontalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, top, 0, 0),
    };

    /// <summary>A card of glass, which hides the stars and lets the colors of the sky through.</summary>
    private Border Glass(UIElement child, double radius = 14) => new()
    {
        Child = child,
        Background = Brush(_palette.Glass),
        BorderBrush = Brush(_palette.Line),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius),
    };

    /// <summary>What blocks, in peach, with what can be done about it.</summary>
    private Border Warning(string text, string? action = null, Action? click = null)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ink = Brush(_palette.Warn);
        grid.Children.Add(new FontIcon { Glyph = ((char)0xE7BA).ToString(), FontSize = 13, Foreground = ink, VerticalAlignment = VerticalAlignment.Center });
        var words = new TextBlock { Text = text, FontSize = 12, Foreground = ink, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        if (action is not null && click is not null)
        {
            Button button = MoonButton(action, primary: false, click);
            Grid.SetColumn(button, 2);
            grid.Children.Add(button);
        }

        return new Border
        {
            Child = grid,
            Background = Brush(_palette.WarnFill),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 8, 10, 8),
        };
    }

    /// <summary>
    /// The colors of the boxes and the round choices of the welcome, the violet of Hoova instead of the accent of Windows
    /// (the Mac's tint): resources of the controls of Windows, given before the screens are built.
    /// </summary>
    private void ColorControls()
    {
        SolidColorBrush ink = Brush(_palette.Ink);
        SolidColorBrush secondary = Brush(_palette.Secondary);
        SolidColorBrush glass = Brush(_palette.Glass);
        SolidColorBrush iris = Brush(Iris);
        SolidColorBrush on = Brush(Night);
        SolidColorBrush white = Brush(Colors.White);
        foreach (string state in new[] { "", "PointerOver", "Pressed" })
        {
            Root.Resources["CheckBoxForegroundUnchecked" + state] = ink;
            Root.Resources["CheckBoxForegroundChecked" + state] = ink;
            Root.Resources["CheckBoxCheckBackgroundStrokeUnchecked" + state] = secondary;
            Root.Resources["CheckBoxCheckBackgroundFillUnchecked" + state] = glass;
            Root.Resources["CheckBoxCheckBackgroundStrokeChecked" + state] = iris;
            Root.Resources["CheckBoxCheckBackgroundFillChecked" + state] = iris;
            Root.Resources["CheckBoxCheckGlyphForegroundChecked" + state] = on;
            Root.Resources["RadioButtonForeground" + state] = ink;
            Root.Resources["RadioButtonOuterEllipseStroke" + state] = secondary;
            Root.Resources["RadioButtonOuterEllipseFill" + state] = glass;
            Root.Resources["RadioButtonOuterEllipseCheckedStroke" + state] = iris;
            Root.Resources["RadioButtonOuterEllipseCheckedFill" + state] = iris;
            Root.Resources["RadioButtonCheckGlyphFill" + state] = white;
        }
    }

    /// <summary>Lightweight styling: the colors of a control of Windows in each of its states, given before it is shown.</summary>
    private static void Restyle(FrameworkElement control, string key, Color normal, Color over, Color pressed, Color disabled)
    {
        control.Resources[key] = new SolidColorBrush(normal);
        control.Resources[key + "PointerOver"] = new SolidColorBrush(over);
        control.Resources[key + "Pressed"] = new SolidColorBrush(pressed);
        control.Resources[key + "Disabled"] = new SolidColorBrush(disabled);
    }

    private static void To(DependencyObject target, string property, double value, double seconds, double delay = 0, EasingFunctionBase? ease = null)
    {
        var animation = new DoubleAnimation
        {
            To = value,
            Duration = new Duration(TimeSpan.FromSeconds(seconds)),
            BeginTime = TimeSpan.FromSeconds(delay),
            EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        var board = new Storyboard();
        board.Children.Add(animation);
        board.Begin();
    }

    private static LinearGradientBrush Gradient(Color[] colors)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        for (int i = 0; i < colors.Length; i++)
        {
            brush.GradientStops.Add(new GradientStop { Offset = i / (double)(colors.Length - 1), Color = colors[i] });
        }

        return brush;
    }

    private static SolidColorBrush Brush(Color color) => new(color);

    private static Color Hex(uint rgb) => ColorHelper.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static Color Alpha(Color color, double alpha) =>
        ColorHelper.FromArgb((byte)Math.Round(alpha * color.A), color.R, color.G, color.B);

    /// <summary>The colors given back to the sky, one per step.</summary>
    [Flags]
    private enum SkyColors
    {
        None = 0,
        Mint = 1,
        Lavender = 2,
        Peach = 4,
        Gold = 8,
    }

    /// <summary>The colors of the welcome (SetupTheme on the Mac): cream on the night in dark mode, night on the dawn in light mode.</summary>
    private sealed class Palette(bool dark)
    {
        public bool Dark { get; } = dark;

        public Color Ink => Dark ? Cream : Night;

        public Color Secondary => Alpha(Ink, Dark ? 0.68 : 0.66);

        /// <summary>The cards: full enough to hide the stars, light enough to let the colors of the sky through.</summary>
        public Color Glass => Dark ? Alpha(Hex(0x261A5E), 0.8) : Alpha(Colors.White, 0.72);

        public Color Selected => Dark ? Alpha(Hex(0x3A2C7A), 0.85) : Alpha(Colors.White, 0.9);

        public Color Line => Dark ? Alpha(Colors.White, 0.16) : Alpha(Night, 0.12);

        /// <summary>The main button, a piece of moon: cream on the night, night on the dawn.</summary>
        public Color Main => Dark ? Cream : Night;

        public Color OnMain => Dark ? Night : Cream;

        public Color Ok => Dark ? Hex(0x9FE8C2) : Hex(0x1F7A4D);

        public Color Warn => Dark ? Peach : Hex(0x9A4F08);

        public Color WarnFill => Alpha(Peach, Dark ? 0.16 : 0.45);

        public Color Star => Dark ? Cream : Purple;

        /// <summary>The moon of a download.</summary>
        public Color Moon => Dark ? Mint : Purple;

        /// <summary>The gray night, before the awakening.</summary>
        public Color[] AsleepSky => Dark ? [Hex(0x121218), Hex(0x1C1B26), Hex(0x25242F)] : [Hex(0xECECEF), Hex(0xF6F6F4)];

        /// <summary>The indigo night (the pastel dawn in light mode).</summary>
        public Color[] AwakeSky => Dark ? [Hex(0x0D0830), Hex(0x191050), Night] : [Hex(0xEAE3FA), Hex(0xF6F1F4), Cream];

        public Color Glow(SkyColors color) => color switch
        {
            SkyColors.Mint => Alpha(Mint, Dark ? 0.3 : 0.95),
            SkyColors.Lavender => Alpha(Iris, Dark ? 0.38 : 0.7),
            SkyColors.Peach => Alpha(Peach, Dark ? 0.26 : 0.6),
            _ => Alpha(MascotGeometry.Gold, Dark ? 0.26 : 0.35),
        };

        /// <summary>The stars ✳ of each color: stronger on the dawn, where the pastel would not show.</summary>
        public Color Sparkle(SkyColors color) => color switch
        {
            SkyColors.Mint => Dark ? Mint : Hex(0x6CC79F),
            SkyColors.Lavender => Dark ? Iris : Purple,
            SkyColors.Peach => Dark ? Peach : Hex(0xE8964F),
            _ => Dark ? MascotGeometry.Gold : Hex(0xD9A400),
        };
    }
}
