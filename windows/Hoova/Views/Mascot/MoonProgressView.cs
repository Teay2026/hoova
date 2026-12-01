// All rights reserved. Not covered by the MIT license: see TRADEMARKS.md.
//
// A little moon that fills, from crescent to full moon: the progress of a preparation (MoonProgress in Mascot.swift).

using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Hoova.Views;

/// <summary>The moon of hoova.svg and its outline, at the size given: its lit part grows with <see cref="Value"/>, from 0 to 1.</summary>
internal sealed partial class MoonProgressView : UserControl
{
    private readonly Ellipse _ring = new() { Width = 65, Height = 65, StrokeThickness = 3 };
    private readonly Path _phase = new();
    private readonly SolidColorBrush _ringBrush = new();
    private readonly SolidColorBrush _phaseBrush = new();
    private double _value;

    public MoonProgressView(Color color)
    {
        IsTabStop = false;
        _ring.Stroke = _ringBrush;
        _phase.Fill = _phaseBrush;
        Canvas.SetLeft(_ring, 0.5);
        Canvas.SetTop(_ring, 0.5);

        // The moon of hoova.svg, its center in the middle of a square of 66.
        var moon = new Canvas
        {
            RenderTransform = new TranslateTransform { X = 33 - MascotGeometry.MoonCenter.X, Y = 33 - MascotGeometry.MoonCenter.Y },
        };
        moon.Children.Add(_phase);
        var square = new Canvas { Width = 66, Height = 66 };
        square.Children.Add(_ring);
        square.Children.Add(moon);
        Content = new Viewbox { Child = square };
        Color = color;
        Value = 0;
    }

    public Color Color
    {
        set
        {
            _ringBrush.Color = ColorHelper.FromArgb(140, value.R, value.G, value.B);
            _phaseBrush.Color = value;
        }
    }

    public double Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(value, 0, 1);
            _phase.Data = MascotGeometry.LunarPhase(0.04 + (0.46 * _value));
        }
    }

    /// <summary>Only the outline of the moon: a step not reached yet.</summary>
    public bool Outline
    {
        set => _phase.Visibility = value ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
    }
}
