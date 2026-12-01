// All rights reserved. Not covered by the MIT license: see TRADEMARKS.md.
//
// The mascot, drawn with XAML shapes from the paths of MascotGeometry, as MascotView on the Mac (Mascot.swift).

using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Hoova.Views;

/// <summary>
/// The mascot, at the size it is given (it stays square). <see cref="Mood"/> picks its face; <see cref="Look"/> moves its round
/// eyes, in points of hoova.svg; <see cref="Openness"/> closes them (0) or opens them (1); <see cref="MoonGlow"/> sets the
/// brightness of its moon, and <see cref="MoonAge"/> draws the moon at that phase (without it, the brand's crescent).
/// <see cref="Awake"/> makes it Hoova awakening: a mint body and a golden full moon. <see cref="Final"/>, from 0 to 1, takes it
/// to its final awakening: white eyes that shine, no mouth, a ring around the moon and an aura of flames, which moves with
/// <see cref="Time"/>. <see cref="Lift"/> makes it float on tiptoe, in points of hoova.svg; <see cref="AuraRoom"/> shows the
/// larger square that the aura and the floating need. <see cref="Step"/> lifts its left foot (-1) or its right one (1). It
/// never takes the pointer: the card decides what the pointer does.
/// </summary>
internal sealed partial class MascotView : UserControl
{
    /// <summary>The square of the final awakening: the frame of the mascot, 140 points larger on every side.</summary>
    public static readonly Rect AuraFrame = new(
        MascotGeometry.Frame.X - 140, MascotGeometry.Frame.Y - 140, MascotGeometry.Frame.Width + 280, MascotGeometry.Frame.Height + 280);

    /// <summary>The bounds of its body in hoova.svg (measured from the path): the aura grows from them.</summary>
    private static readonly Rect BodyBounds = new(336.8, 294.0, 349.2, 429.3);

    /// <summary>Its eyes at the final awakening: a sun around, white in the middle.</summary>
    private static readonly Color SunColor = Hex(0xFFD84A);
    private static readonly Color EyeRimColor = Hex(0xFFF1A6);
    private static readonly Point[] LitEyes = [new(410, 507), new(546, 507)];

    private readonly Ellipse[] _feet = [Foot(), Foot()];
    private readonly Path _shadow = Shape(MascotGeometry.Body);
    private readonly Path _light = Shape(MascotGeometry.Light);
    private readonly Path _ear = Shape(MascotGeometry.Ear);
    private readonly Path _crease = Shape(MascotGeometry.Crease);
    private readonly Ellipse _glow = Circle(66);
    private readonly Ellipse _disc = Circle(MascotGeometry.MoonRadius);
    private readonly Path _crescent = Shape(MascotGeometry.Crescent);
    private readonly Path _phase = new();
    private readonly Ellipse _highlight = new() { Width = 14, Height = 11, Fill = new SolidColorBrush(Colors.White) };
    private readonly Canvas _face = new();
    private readonly List<(Ellipse Shape, MascotEye Eye)> _eyes = [];

    // The final awakening: its shadow on the ground, its aura, its tiptoes, its ring and its lit eyes.
    private readonly Canvas _figure = new();
    private readonly Canvas _frame = new();
    private readonly TranslateTransform _framing = new();
    private readonly Canvas _raised = new();
    private readonly TranslateTransform _rise = new();
    private readonly Ellipse _ground = new() { Visibility = Visibility.Collapsed };
    private readonly RadialGradientBrush _groundBrush = Soft();
    private readonly Ellipse _auraOuter = new() { Visibility = Visibility.Collapsed };
    private readonly RadialGradientBrush _auraOuterBrush = Soft();
    private readonly Ellipse _auraInner = new() { Visibility = Visibility.Collapsed };
    private readonly RadialGradientBrush _auraInnerBrush = Soft();
    private readonly (Ellipse Shape, RadialGradientBrush Brush)[] _tongues = [Tongue(), Tongue(), Tongue()];
    private readonly Path _tiptoes = new() { Visibility = Visibility.Collapsed };
    private readonly TranslateTransform[] _tiptoePlaces = [new(), new()];
    private readonly Ellipse _ring = Circle(47);
    private readonly Canvas _lit = new() { Visibility = Visibility.Collapsed };
    private readonly (Ellipse Sun, RadialGradientBrush Glow, Ellipse White, Path Line)[] _litEyes = [LitEye(), LitEye()];

    private readonly SolidColorBrush _feetBrush = new();
    private readonly SolidColorBrush _shadowBrush = new();
    private readonly SolidColorBrush _bodyBrush = new();
    private readonly SolidColorBrush _earBrush = new();
    private readonly SolidColorBrush _creaseBrush = new();
    private readonly SolidColorBrush _moonBrush = new(MascotGeometry.MoonColor);
    private readonly SolidColorBrush _discBrush = new(MascotGeometry.MoonColor);
    private readonly SolidColorBrush _faceBrush = new(MascotGeometry.FaceColor);

    private MascotMood _mood = MascotMood.Happy;
    private Point _look;
    private double _openness = 1;
    private double _moonGlow = 1;
    private double? _moonAge;
    private bool _awake;
    private double _step;
    private double _final;
    private double _lift;
    private double _time;
    private bool _auraRoom;

    public MascotView()
    {
        IsHitTestVisible = false;
        _glow.Fill = GoldGlow();
        _disc.Fill = _discBrush;
        _crescent.Fill = _moonBrush;
        _phase.Fill = _moonBrush;
        Canvas.SetLeft(_highlight, MascotGeometry.MoonCenter.X - 19);
        Canvas.SetTop(_highlight, MascotGeometry.MoonCenter.Y - 19);
        foreach (Ellipse foot in _feet)
        {
            foot.Fill = _feetBrush;
        }

        _shadow.Fill = _shadowBrush;
        _light.Fill = _bodyBrush;
        _ear.Fill = _earBrush;
        _crease.Fill = _creaseBrush;
        _ground.Fill = _groundBrush;
        _auraOuter.Fill = _auraOuterBrush;
        _auraInner.Fill = _auraInnerBrush;
        _tiptoes.Fill = _feetBrush;
        _tiptoes.Data = Tiptoes(_tiptoePlaces);
        _ring.Fill = null;
        _ring.Stroke = new SolidColorBrush(WithAlpha(MascotGeometry.Gold, 0.9));
        _ring.StrokeThickness = 7;
        _ring.Visibility = Visibility.Collapsed;
        foreach ((Ellipse sun, _, Ellipse white, Path line) in _litEyes)
        {
            _lit.Children.Add(sun);
            _lit.Children.Add(white);
            _lit.Children.Add(line);
        }

        // Its feet are behind the body: only what passes under the legs shows. What floats with it is raised together;
        // its shadow and its aura stay where they are drawn.
        _raised.RenderTransform = _rise;
        UIElement[] raised =
        [
            _feet[0], _feet[1], _tiptoes, _shadow, _light, _ear, _crease, _glow, _ring, _disc, _crescent, _phase, _highlight, _face,
            _lit,
        ];
        foreach (UIElement part in raised)
        {
            _raised.Children.Add(part);
        }

        _figure.RenderTransform = _framing;
        _figure.Children.Add(_ground);
        _figure.Children.Add(_auraOuter);
        _figure.Children.Add(_auraInner);
        foreach ((Ellipse tongue, _) in _tongues)
        {
            _figure.Children.Add(tongue);
        }

        _figure.Children.Add(_raised);
        _frame.Children.Add(_figure);
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _frame };

        ApplyFrame();
        ApplyColors();
        ApplyMoon();
        ApplyFace();
        ApplyFeet();
        ActualThemeChanged += (_, _) => ApplyFinal();
    }

    public MascotMood Mood
    {
        get => _mood;
        set
        {
            if (_mood != value)
            {
                _mood = value;
                ApplyFace();
                ApplyFinal();
            }
        }
    }

    public Point Look
    {
        get => _look;
        set
        {
            if (_look != value)
            {
                _look = value;
                ApplyEyes();
                ApplyFinal();
            }
        }
    }

    public double Openness
    {
        get => _openness;
        set
        {
            if (_openness != value)
            {
                _openness = value;
                ApplyEyes();
            }
        }
    }

    public double MoonGlow
    {
        get => _moonGlow;
        set
        {
            if (_moonGlow != value)
            {
                _moonGlow = value;
                ApplyMoon();
            }
        }
    }

    public double? MoonAge
    {
        get => _moonAge;
        set
        {
            if (_moonAge != value)
            {
                _moonAge = value;
                ApplyMoon();
            }
        }
    }

    public bool Awake
    {
        get => _awake;
        set
        {
            if (_awake != value)
            {
                _awake = value;
                ApplyColors();
                ApplyMoon();
                ApplyFinal();
            }
        }
    }

    public double Step
    {
        get => _step;
        set
        {
            if (_step != value)
            {
                _step = value;
                ApplyFeet();
            }
        }
    }

    /// <summary>From 0 to 1: Hoova awakening becomes its final awakening.</summary>
    public double Final
    {
        get => _final;
        set
        {
            value = Math.Clamp(value, 0, 1);
            if (_final != value)
            {
                _final = value;
                ApplyFinal();
            }
        }
    }

    /// <summary>How high it floats, in points of hoova.svg: on tiptoe above 8, its shadow left on the ground.</summary>
    public double Lift
    {
        get => _lift;
        set
        {
            if (_lift != value)
            {
                _lift = value;
                ApplyFeet();
                ApplyFinal();
            }
        }
    }

    /// <summary>The time, in seconds: the aura moves and the lit eyes pulse with it.</summary>
    public double Time
    {
        get => _time;
        set
        {
            if (_time != value)
            {
                _time = value;
                ApplyFinal();
            }
        }
    }

    /// <summary>
    /// The view shows <see cref="AuraFrame"/>, the room of the aura and the floating: it must then be 760 / 480 times larger
    /// to keep the mascot the same size.
    /// </summary>
    public bool AuraRoom
    {
        get => _auraRoom;
        set
        {
            if (_auraRoom != value)
            {
                _auraRoom = value;
                ApplyFrame();
            }
        }
    }

    private void ApplyFrame()
    {
        Rect frame = _auraRoom ? AuraFrame : MascotGeometry.Frame;
        _frame.Width = frame.Width;
        _frame.Height = frame.Height;
        _framing.X = -frame.X;
        _framing.Y = -frame.Y;
    }

    private void ApplyColors()
    {
        MascotPalette palette = _awake ? MascotGeometry.Mint : MascotGeometry.Lavender;
        _feetBrush.Color = palette.Feet;
        _shadowBrush.Color = palette.Shadow;
        _bodyBrush.Color = palette.Body;
        _earBrush.Color = palette.Ear;
        _creaseBrush.Color = palette.Crease;
    }

    /// <summary>Awake, a golden full moon that shines; otherwise the real phase of the moon, or the brand's crescent.</summary>
    private void ApplyMoon()
    {
        _glow.Visibility = _highlight.Visibility = _awake ? Visibility.Visible : Visibility.Collapsed;
        _disc.Visibility = _awake || _moonAge is not null ? Visibility.Visible : Visibility.Collapsed;
        _phase.Visibility = !_awake && _moonAge is not null ? Visibility.Visible : Visibility.Collapsed;
        _crescent.Visibility = !_awake && _moonAge is null ? Visibility.Visible : Visibility.Collapsed;
        if (_awake)
        {
            _glow.Opacity = _moonGlow;
            _discBrush.Color = MascotGeometry.Gold;
            _disc.Opacity = _moonGlow;
            _highlight.Opacity = 0.55 * _moonGlow;
        }
        else
        {
            _discBrush.Color = MascotGeometry.MoonColor;
            _disc.Opacity = 0.22 * _moonGlow;
            _phase.Opacity = _crescent.Opacity = _moonGlow;
            if (_moonAge is { } age)
            {
                _phase.Data = MascotGeometry.LunarPhase(age);
            }
        }
    }

    private void ApplyFace()
    {
        _face.Children.Clear();
        _eyes.Clear();
        MascotFace face = MascotGeometry.Face(_mood);
        foreach (MascotEye eye in face.Eyes)
        {
            var shape = new Ellipse { Fill = _faceBrush };
            _face.Children.Add(shape);
            _eyes.Add((shape, eye));
        }

        foreach (MascotMark mark in face.Marks)
        {
            var path = new Path { Data = SvgPath.Parse(mark.Path) };
            if (mark.Width > 0)
            {
                path.Stroke = _faceBrush;
                path.StrokeThickness = mark.Width;
                path.StrokeStartLineCap = path.StrokeEndLineCap = PenLineCap.Round;
                path.StrokeLineJoin = PenLineJoin.Round;
            }
            else
            {
                path.Fill = _faceBrush;
            }

            _face.Children.Add(path);
        }

        ApplyEyes();
    }

    private void ApplyEyes()
    {
        foreach ((Ellipse shape, MascotEye eye) in _eyes)
        {
            double height = 2 * eye.Radius * Math.Max(_openness, 0.12);
            shape.Width = 2 * eye.Radius;
            shape.Height = height;
            Canvas.SetLeft(shape, eye.X + _look.X - eye.Radius);
            Canvas.SetTop(shape, eye.Y + _look.Y - (height / 2));
        }
    }

    /// <summary>Its little feet, under the legs and turned a little outward; a step lifts one. Floating, it is on tiptoe.</summary>
    private void ApplyFeet()
    {
        bool tiptoe = _lift > 8;
        (double X, double Angle, double Lift)[] feet = [(419, -0.1, Math.Max(-_step, 0)), (593, 0.1, Math.Max(_step, 0))];
        for (int i = 0; i < feet.Length; i++)
        {
            Ellipse foot = _feet[i];
            foot.Visibility = tiptoe ? Visibility.Collapsed : Visibility.Visible;
            Canvas.SetLeft(foot, feet[i].X - 33);
            Canvas.SetTop(foot, 724 - (22 * feet[i].Lift) - 23);
            ((RotateTransform)foot.RenderTransform).Angle = feet[i].Angle * 180 / Math.PI;
        }

        // On tiptoe, heels raised: two drops, point down, which almost reach the ground (in the raised frame).
        _tiptoes.Visibility = tiptoe ? Visibility.Visible : Visibility.Collapsed;
        foreach (TranslateTransform place in _tiptoePlaces)
        {
            place.Y = MascotGeometry.Ground + _lift - 36;
        }
    }

    /// <summary>
    /// The final awakening, as the Mac draws it: raised by <see cref="Lift"/>, its shadow left on the ground; behind it, two
    /// silhouettes of light (mint, then gold) that waver, and tongues of flame that rise and fade; a ring of gold around
    /// its moon; its face fades, and white eyes light up in a little sun. The Mac blurs the silhouettes and the flames:
    /// XAML has no blur, so they are soft radial lights, which look the same at the size of the card.
    /// </summary>
    private void ApplyFinal()
    {
        double final = _final;
        double lift = _lift;
        double time = _time;
        _rise.Y = -lift;

        // Floating, its shadow stays on the ground, smaller and lighter as it rises.
        bool floating = lift > 2;
        _ground.Visibility = floating ? Visibility.Visible : Visibility.Collapsed;
        if (floating)
        {
            double spread = Math.Max(0.6, 1 - (lift / 160));
            double strength = Math.Min(lift / 20, 1) * (ActualTheme == ElementTheme.Dark ? 0.35 : 0.16);
            Light(_ground, _groundBrush, new Point(515, MascotGeometry.Ground), (105 * spread) + 7, 14, Colors.Black, strength, 0.5);
        }

        bool lit = final > 0;
        _auraOuter.Visibility = _auraInner.Visibility = lit ? Visibility.Visible : Visibility.Collapsed;
        _ring.Visibility = lit && _awake ? Visibility.Visible : Visibility.Collapsed;
        _lit.Visibility = lit ? Visibility.Visible : Visibility.Collapsed;
        _face.Opacity = 1 - final;
        _face.Visibility = final >= 1 ? Visibility.Collapsed : Visibility.Visible;
        foreach ((Ellipse tongue, _) in _tongues)
        {
            tongue.Visibility = lit ? Visibility.Visible : Visibility.Collapsed;
        }

        if (!lit)
        {
            return;
        }

        double Wave(double period, double phase = 0) => Math.Sin((2 * Math.PI * time / period) + phase);

        // Two silhouettes, grown around the bottom of its body: mint outside, gold inside.
        var basePoint = new Point(515 + (5 * Wave(1.3)), 735 - lift);
        Silhouette(_auraOuter, _auraOuterBrush, basePoint, 1.17 + (0.02 * Wave(1.1)), 1.28 + (0.05 * Wave(0.9)), 26, lift,
            MascotGeometry.Mint.Body, 0.6 * final);
        Silhouette(_auraInner, _auraInnerBrush, basePoint, 1.08, 1.18 + (0.05 * Wave(0.7, 1)), 16, lift,
            MascotGeometry.Gold, (0.5 + (0.1 * Wave(1.6))) * final);

        // Tongues of flame, which rise and fade, each at its own time.
        double[] places = [452, 515, 578];
        for (int i = 0; i < _tongues.Length; i++)
        {
            double phase = ((time / 1.2) + (i * 0.37)) % 1;
            if (phase < 0)
            {
                phase += 1;
            }

            Color color = i == 1 ? MascotGeometry.Gold : MascotGeometry.Mint.Body;
            var center = new Point(places[i] + (8 * Wave(0.8, i)), 315 - lift - (phase * 60));
            (Ellipse shape, RadialGradientBrush brush) = _tongues[i];
            Light(shape, brush, center, 13 + 9, 35 + 9, color, 0.7 * Math.Sin(Math.PI * phase) * final, 0.35);
        }

        // The ring of light tightens around the moon during the transformation.
        double radius = 47 + (30 * (1 - final));
        _ring.Width = _ring.Height = 2 * radius;
        Canvas.SetLeft(_ring, MascotGeometry.MoonCenter.X - radius);
        Canvas.SetTop(_ring, MascotGeometry.MoonCenter.Y - radius);
        _ring.Opacity = final;

        // The white eyes light up before the others fade: no grey look between the two.
        _lit.Opacity = Math.Min(final * 1.6, 1);
        double glow = 66 + (6 * Math.Sin(2 * Math.PI * time / 1.6));
        for (int i = 0; i < _litEyes.Length; i++)
        {
            (Ellipse sun, RadialGradientBrush light, Ellipse white, Path line) = _litEyes[i];
            var eye = new Point(LitEyes[i].X + _look.X, LitEyes[i].Y + _look.Y);
            sun.Width = sun.Height = 2 * glow;
            Canvas.SetLeft(sun, eye.X - glow);
            Canvas.SetTop(sun, eye.Y - glow);
            light.GradientStops[0].Offset = 10 / glow;

            // It smiles, or closes its eyes in pain: the same strokes as its face, in light.
            bool drawn = _mood is MascotMood.Proud or MascotMood.Hurt;
            white.Visibility = drawn ? Visibility.Collapsed : Visibility.Visible;
            line.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(white, eye.X - 23);
            Canvas.SetTop(white, eye.Y - 23);
            if (drawn)
            {
                double side = i == 0 ? 1 : -1;
                line.Data = SvgPath.Parse(_mood == MascotMood.Proud
                    ? Invariant($"M{eye.X - 22},{eye.Y + 9} Q{eye.X},{eye.Y - 22} {eye.X + 22},{eye.Y + 9}")
                    : Invariant($"M{eye.X - (16 * side)},{eye.Y - 13} L{eye.X + (14 * side)},{eye.Y} L{eye.X - (16 * side)},{eye.Y + 13}"));
            }
        }
    }

    /// <summary>A silhouette of its body, grown around <paramref name="basePoint"/> and blurred: a soft oval of light.</summary>
    private static void Silhouette(
        Ellipse shape, RadialGradientBrush brush, Point basePoint, double scaleX, double scaleY, double blur, double lift, Color color,
        double alpha)
    {
        double left = basePoint.X + ((BodyBounds.Left - basePoint.X) * scaleX);
        double right = basePoint.X + ((BodyBounds.Right - basePoint.X) * scaleX);
        double top = basePoint.Y + ((BodyBounds.Top - lift - basePoint.Y) * scaleY);
        double bottom = basePoint.Y + ((BodyBounds.Bottom - lift - basePoint.Y) * scaleY);
        var center = new Point((left + right) / 2, (top + bottom) / 2);
        double radiusX = ((right - left) / 2) + blur;
        Light(shape, brush, center, radiusX, ((bottom - top) / 2) + blur, color, alpha, 1 - (2 * blur / radiusX));
    }

    /// <summary>An oval of light: full up to <paramref name="solid"/> of its radius, then fading to nothing.</summary>
    private static void Light(Ellipse shape, RadialGradientBrush brush, Point center, double radiusX, double radiusY, Color color, double alpha, double solid)
    {
        shape.Width = 2 * radiusX;
        shape.Height = 2 * radiusY;
        Canvas.SetLeft(shape, center.X - radiusX);
        Canvas.SetTop(shape, center.Y - radiusY);
        Color full = WithAlpha(color, Math.Clamp(alpha, 0, 1));
        brush.GradientStops[0].Color = full;
        brush.GradientStops[1].Color = full;
        brush.GradientStops[1].Offset = Math.Clamp(solid, 0, 0.99);
        brush.GradientStops[2].Color = WithAlpha(color, 0);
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

    private static (Ellipse, RadialGradientBrush) Tongue()
    {
        RadialGradientBrush brush = Soft();
        return (new Ellipse { Fill = brush, Visibility = Visibility.Collapsed }, brush);
    }

    private static (Ellipse, RadialGradientBrush, Ellipse, Path) LitEye()
    {
        var glow = new RadialGradientBrush { FallbackColor = Colors.Transparent };
        glow.GradientStops.Add(new GradientStop { Offset = 0.15, Color = WithAlpha(SunColor, 0.8) });
        glow.GradientStops.Add(new GradientStop { Offset = 1, Color = WithAlpha(SunColor, 0) });
        var white = new RadialGradientBrush { FallbackColor = Colors.White };
        white.GradientStops.Add(new GradientStop { Offset = 0, Color = Colors.White });
        white.GradientStops.Add(new GradientStop { Offset = 0.6, Color = Colors.White });
        white.GradientStops.Add(new GradientStop { Offset = 1, Color = EyeRimColor });
        var line = new Path
        {
            Stroke = new SolidColorBrush(Colors.White),
            StrokeThickness = 14,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Visibility = Visibility.Collapsed,
        };
        return (new Ellipse { Fill = glow }, glow, new Ellipse { Width = 46, Height = 46, Fill = white }, line);
    }

    /// <summary>On tiptoe: two drops, point down, turned a little inward.</summary>
    private static GeometryGroup Tiptoes(TranslateTransform[] places)
    {
        var group = new GeometryGroup();
        (double X, double Angle)[] toes = [(428, 0.18), (584, -0.18)];
        for (int i = 0; i < toes.Length; i++)
        {
            // A drop of 30 by 62, round on top and pointed at the bottom (drop(width:height:pointDown:) on the Mac).
            Geometry drop = SvgPath.Parse("M0,-31 C30,-31 13.5,18.6 0,31 C-13.5,18.6 -30,-31 0,-31 Z");
            places[i].X = toes[i].X;
            var turn = new TransformGroup();
            turn.Children.Add(new RotateTransform { Angle = toes[i].Angle * 180 / Math.PI });
            turn.Children.Add(places[i]);
            drop.Transform = turn;
            group.Children.Add(drop);
        }

        return group;
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private static Ellipse Foot() => new() { Width = 66, Height = 46, RenderTransform = new RotateTransform { CenterX = 33, CenterY = 23 } };

    private static Path Shape(string data) => new() { Data = SvgPath.Parse(data) };

    private static Ellipse Circle(double radius)
    {
        var circle = new Ellipse { Width = 2 * radius, Height = 2 * radius };
        Canvas.SetLeft(circle, MascotGeometry.MoonCenter.X - radius);
        Canvas.SetTop(circle, MascotGeometry.MoonCenter.Y - radius);
        return circle;
    }

    /// <summary>The light of the golden moon, which fades out around it.</summary>
    private static RadialGradientBrush GoldGlow()
    {
        var glow = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
            FallbackColor = Colors.Transparent,
        };
        glow.GradientStops.Add(new GradientStop { Offset = 24.0 / 66, Color = WithAlpha(MascotGeometry.Gold, 0.7) });
        glow.GradientStops.Add(new GradientStop { Offset = 1, Color = WithAlpha(MascotGeometry.Gold, 0) });
        return glow;
    }

    private static Color Hex(uint rgb) => ColorHelper.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static Color WithAlpha(Color color, double alpha) =>
        ColorHelper.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);
}
