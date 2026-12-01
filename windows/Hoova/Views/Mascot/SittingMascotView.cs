// All rights reserved. Not covered by the MIT license: see TRADEMARKS.md.
//
// Hoova sitting on an edge, legs dangling (SittingMascot in Mascot.swift).

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Hoova.Views;

/// <summary>
/// Hoova sitting on an edge: its body stops at the edge (at 690 in hoova.svg), and its legs hang in front of what holds it.
/// The view is as wide as it is given; the edge is at <see cref="Seat"/> of its width from its top.
/// </summary>
internal sealed partial class SittingMascotView : UserControl
{
    /// <summary>The edge, in part of the width of the view, from its top.</summary>
    public const double Seat = (690.0 - 268) / 480;

    /// <summary>The height of the view, in part of its width: the body down to the edge, then the legs that hang.</summary>
    public const double Tall = Seat + 0.2;

    public SittingMascotView(double side, MascotMood mood)
    {
        IsHitTestVisible = false;
        Width = side;
        Height = side * Tall;
        Mascot = new MascotView { Width = side, Height = side, Mood = mood, MoonAge = MascotGeometry.MoonAge(DateTimeOffset.Now) };
        var body = new Grid
        {
            Width = side,
            Height = side * Seat,
            VerticalAlignment = VerticalAlignment.Top,
            Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(-side, -side, 3 * side, side + (side * Seat)) },
        };
        body.Children.Add(Mascot);
        Mascot.VerticalAlignment = VerticalAlignment.Top;
        var canvas = new Canvas { Width = side, Height = side * Tall };
        canvas.Children.Add(body);
        foreach (double x in new[] { 425.0, 587.0 })
        {
            // A leg, then its foot, turned a little outward like its feet standing.
            double width = side * 0.12;
            double top = (side * Seat) + (side * 0.085) - (((side * 0.1) + (side * 0.1) - (side * 0.035)) / 2);
            var leg = new Canvas { RenderTransform = new RotateTransform { Angle = x < 500 ? 8 : -8 } };
            leg.Children.Add(Shape(new Rectangle { Width = width, Height = side * 0.1, RadiusX = side * 0.05, RadiusY = side * 0.05 },
                MascotGeometry.Lavender.Shadow, -width / 2, 0));
            leg.Children.Add(Shape(new Ellipse { Width = side * 0.14, Height = side * 0.1 }, MascotGeometry.Lavender.Feet,
                -side * 0.07, (side * 0.1) - (side * 0.035)));
            Canvas.SetLeft(leg, (x - 272) / 480 * side);
            Canvas.SetTop(leg, top);
            canvas.Children.Add(leg);
        }

        Content = canvas;
    }

    public MascotView Mascot { get; }

    private static Microsoft.UI.Xaml.Shapes.Shape Shape(Microsoft.UI.Xaml.Shapes.Shape shape, Windows.UI.Color color, double left, double top)
    {
        shape.Fill = new SolidColorBrush(color);
        Canvas.SetLeft(shape, left);
        Canvas.SetTop(shape, top);
        return shape;
    }
}
