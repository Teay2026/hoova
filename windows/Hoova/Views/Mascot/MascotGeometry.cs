// All rights reserved. Not covered by the MIT license: see TRADEMARKS.md.
//
// Hoova's mascot, as drawn on the Mac (Mascot.swift): its paths, colors and faces, in the coordinates of hoova.svg.

using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Hoova.Views;

/// <summary>A face for each moment of an explanation.</summary>
internal enum MascotMood
{
    /// <summary>The answer comes from the model; and in the logo.</summary>
    Happy,

    /// <summary>Eyes squeezed with joy: the answer comes from the document, and its smile once it read the answer.</summary>
    Proud,

    /// <summary>It reads, then follows the text with its eyes while it is written.</summary>
    Reading,

    /// <summary>"Hmm": the model is not sure.</summary>
    Doubtful,

    /// <summary>Waking up: the model is coming into memory.</summary>
    Sleepy,

    /// <summary>Looking around: nothing under the pointer.</summary>
    Searching,

    /// <summary>Squinting: a picture of one color, most likely a protected video.</summary>
    Squinting,

    /// <summary>Lost: an error, or no answer.</summary>
    Lost,

    /// <summary>Clicked on: it closes its eyes, as if it hurt.</summary>
    Hurt,
}

/// <summary>A round eye, which can look elsewhere and blink.</summary>
internal readonly record struct MascotEye(double X, double Y, double Radius);

/// <summary>A mark of the face: stroked when it has a width, filled otherwise.</summary>
internal readonly record struct MascotMark(string Path, double Width = 0);

internal sealed record MascotFace(MascotEye[] Eyes, MascotMark[] Marks);

/// <summary>The colors of the body: lavender, or the mint of its moon for Hoova awakening.</summary>
internal sealed record MascotPalette(Color Shadow, Color Body, Color Ear, Color Crease, Color Feet);

internal static class MascotGeometry
{
    /// <summary>The square of hoova.svg the mascot stands in, lowered by 6: its bottom is just under the feet.</summary>
    public static readonly Rect Frame = new(272, 268, 480, 480);

    /// <summary>The ground: the bottom of its feet, standing.</summary>
    public const double Ground = 748;

    public static readonly Point MoonCenter = new(474.985, 427.998);

    public const double MoonRadius = 31;

    public const string Body =
        "M440 718C418 728 396 718 398 694C368 672 339 638 337 580C335 522 352 474 368 442C374 410 370 372 385 356" +
        "C398 342 424 346 440 360C468 336 504 312 528 298C546 288 560 298 562 314C566 334 572 348 584 356" +
        "C602 344 634 346 645 372C651 398 655 432 668 466C690 522 694 592 668 640C652 668 632 684 616 690" +
        "C618 712 600 728 576 722C556 718 546 702 540 693C512 696 482 694 470 690C466 704 456 714 440 718Z";

    // The light on its body, its ear and the crease of its left leg. The Mac clips them by the silhouette; XAML clips only
    // by a rectangle, so they are cut once and for all: the paths of Mascot.swift intersected with the body (within 0.01).

    public const string Light =
        "M542.06 294C552.93 294.1 560.56 302.5 562 314C566 334 572 348 584 356C602 344 634 346 645 372" +
        "C647.06 380.94 648.89 390.82 650.93 401.32L651.08 402.13L651.43 405.91C657.66 475.09 661.25 532.75 650 574" +
        "C612 650 452 670 340 606L339.92 605.99L339.82 605.48C338.28 597.54 337.31 589.06 337 580" +
        "C335 522 352 474 368 442C374 410 370 372 385 356C398 342 424 346 440 360C468 336 504 312 528 298" +
        "C533.06 295.19 537.81 293.96 542.06 294Z";

    public const string Ear =
        "M549.88 295.69L550.43 295.95C556.75 299.1 560.97 305.75 562 314C566 334 572 348 584 356" +
        "C586.81 354.12 589.97 352.59 593.33 351.44L594.05 351.2L594.52 351.41C595.01 351.62 595.5 351.81 596 352" +
        "C592 360 584 362 574 356C556 340 552 318 545 300C546.42 297.97 547.97 296.6 549.56 295.84L549.88 295.69Z";

    public const string Crease =
        "M428 676C439.25 681.62 452.26 689.01 463.73 698.15L465.8 699.84L465.2 700.82C462.67 704.8 459.42 708.25 455.47 711.07" +
        "L455.24 711.23L454.1 710.1C444.52 700.49 433.62 689.12 428 676Z";

    /// <summary>The brand's crescent: the big circle of the moon minus a smaller one.</summary>
    public const string Crescent = "M474.6 397A31 31 0 1 0 505.9 430.3A23 23 0 0 1 474.6 397Z";

    public static readonly MascotPalette Lavender = new(
        Shadow: Hex(0x9F88EE), Body: Hex(0xC4B1FB), Ear: Hex(0xA890F1), Crease: Hex(0x6A4FD0), Feet: Hex(0x8A6FE4));

    public static readonly MascotPalette Mint = new(
        Shadow: Hex(0xA3E6C4), Body: Hex(0xC9F4DD), Ear: Hex(0xB3EDCF), Crease: Hex(0x6CC79F), Feet: Hex(0x86D6AF));

    public static readonly Color MoonColor = Hex(0xC9F4DD);

    /// <summary>The moon of Hoova awakening: full, of a bright gold.</summary>
    public static readonly Color Gold = Hex(0xFFCC3D);

    public static readonly Color FaceColor = Hex(0x26174F);

    public static MascotFace Face(MascotMood mood) => mood switch
    {
        MascotMood.Happy => new([new(410, 507, 21), new(546, 507, 21)], [new("M447 526Q475 533 503 526Q502 552 475 553Q448 552 447 526Z")]),
        MascotMood.Proud => new([], [
            new("M388 516Q410 494 432 516", 14),
            new("M524 516Q546 494 568 516", 14),
            new("M440 530Q475 540 510 530Q508 566 475 567Q442 566 440 530Z"),
        ]),
        MascotMood.Reading => new([new(410, 507, 19), new(546, 507, 19)], [new("M460 548Q474 554 488 548", 13)]),
        MascotMood.Doubtful => new(
            [new(410, 510, 20), new(546, 512, 15)], [new("M524 478L566 466", 12), new("M455 546L497 536", 12)]),
        MascotMood.Sleepy => new([], [
            new("M388 508Q410 524 432 508", 14),
            new("M524 508Q546 524 568 508", 14),
            new("M462 542Q475 548 488 542", 14),
        ]),
        MascotMood.Searching => new([new(410, 503, 20), new(546, 503, 20)], [new("M459 540A11 12 0 1 0 481 540A11 12 0 1 0 459 540Z")]),
        MascotMood.Squinting => new([], [new("M388 507H432", 15), new("M524 507H568", 15), new("M458 541H492", 15)]),
        MascotMood.Lost => new([new(410, 507, 21), new(546, 503, 14)], [new("M448 542Q461 530 474 542T500 542", 12)]),
        _ => new([], [
            new("M392 494L426 507L392 520", 13),
            new("M564 494L530 507L564 520", 13),
            new("M455 548Q465 540 475 548T495 548", 11),
        ]),
    };

    /// <summary>
    /// The age of the moon, from 0 (new moon) to 1 (the next one): a cycle of 29.530588853 days since the new moon of
    /// 6 January 2000 at 18:14 UTC. Close enough to draw its phase, without the network.
    /// </summary>
    public static double MoonAge(DateTimeOffset now)
    {
        double days = (now.ToUnixTimeMilliseconds() / 1000.0 - 947_182_440) / 86_400;
        double age = days / 29.530588853 % 1;
        return age < 0 ? age + 1 : age;
    }

    /// <summary>The lit part of the moon at this age, instead of the brand's crescent, tilted like it.</summary>
    public static PathGeometry LunarPhase(double age)
    {
        const double r = MoonRadius;
        const double k = 0.5523; // a quarter of a circle or an ellipse in one Bézier curve
        bool waxing = age < 0.5;

        // The edge of the shadow: from r (new moon) to -r (full moon).
        double edge = r * Math.Cos(2 * Math.PI * (waxing ? age : 1 - age));

        // Waxing, it is lit on the right; then on the left as it wanes. Tilted by 30 degrees, around the moon's center.
        double sx = waxing ? 1 : -1;
        double cos = Math.Cos(-Math.PI / 6);
        double sin = Math.Sin(-Math.PI / 6);
        Point P(double x, double y) =>
            new((cos * sx * x) - (sin * y) + MoonCenter.X, (sin * sx * x) + (cos * y) + MoonCenter.Y);

        var figure = new PathFigure { StartPoint = P(0, -r), IsClosed = true, IsFilled = true };
        figure.Segments.Add(new BezierSegment { Point1 = P(k * r, -r), Point2 = P(r, -k * r), Point3 = P(r, 0) });
        figure.Segments.Add(new BezierSegment { Point1 = P(r, k * r), Point2 = P(k * r, r), Point3 = P(0, r) });
        figure.Segments.Add(new BezierSegment { Point1 = P(k * edge, r), Point2 = P(edge, k * r), Point3 = P(edge, 0) });
        figure.Segments.Add(new BezierSegment { Point1 = P(edge, -k * r), Point2 = P(k * edge, -r), Point3 = P(0, -r) });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static Color Hex(uint hex) => ColorHelper.FromArgb(255, (byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
}
