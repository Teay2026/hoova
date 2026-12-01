using System.Globalization;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Hoova.Views;

/// <summary>
/// Reads path data in absolute coordinates (M, L, H, V, C, Q, T, A, Z) into a geometry, as Brand.path does on the Mac.
/// It is the syntax of SVG and of XAML markup; XAML only parses it in markup, and the mascot is drawn in code.
/// </summary>
internal static class SvgPath
{
    public static PathGeometry Parse(string data)
    {
        var geometry = new PathGeometry();
        PathFigure? figure = null;
        var values = new List<double>(7);
        char command = 'M';
        Point current = default;
        Point? control = null; // the last control point of a quadratic curve, which T reflects
        int index = 0;
        while (index < data.Length)
        {
            char c = data[index];
            if (char.IsAsciiLetter(c))
            {
                command = c;
                index++;
                if (c == 'Z' && figure is not null)
                {
                    figure.IsClosed = true;
                    current = figure.StartPoint;
                    control = null;
                }

                continue;
            }

            if (c is ' ' or ',')
            {
                index++;
                continue;
            }

            int start = index;
            if (c is '-' or '+')
            {
                index++;
            }

            while (index < data.Length && (char.IsAsciiDigit(data[index]) || data[index] == '.'))
            {
                index++;
            }

            values.Add(double.Parse(data.AsSpan(start, index - start), CultureInfo.InvariantCulture));
            int needed = command switch
            {
                'H' or 'V' => 1,
                'M' or 'L' or 'T' => 2,
                'Q' => 4,
                'C' => 6,
                'A' => 7,
                _ => throw new FormatException($"Unsupported path command '{command}'."),
            };
            if (values.Count < needed)
            {
                continue;
            }

            Point? next = null;
            switch (command)
            {
                case 'M':
                    figure = new PathFigure { StartPoint = At(0), IsFilled = true };
                    geometry.Figures.Add(figure);
                    current = At(0);
                    command = 'L'; // the points after M are lines
                    break;
                case 'L':
                    current = Add(new LineSegment { Point = At(0) }, At(0));
                    break;
                case 'H':
                    current = Add(new LineSegment { Point = new Point(values[0], current.Y) }, new Point(values[0], current.Y));
                    break;
                case 'V':
                    current = Add(new LineSegment { Point = new Point(current.X, values[0]) }, new Point(current.X, values[0]));
                    break;
                case 'C':
                    current = Add(new BezierSegment { Point1 = At(0), Point2 = At(2), Point3 = At(4) }, At(4));
                    break;
                case 'Q':
                    next = At(0);
                    current = Add(new QuadraticBezierSegment { Point1 = At(0), Point2 = At(2) }, At(2));
                    break;
                case 'T':
                    Point reflected = control is { } q ? new Point((2 * current.X) - q.X, (2 * current.Y) - q.Y) : current;
                    next = reflected;
                    current = Add(new QuadraticBezierSegment { Point1 = reflected, Point2 = At(0) }, At(0));
                    break;
                case 'A':
                    current = Add(
                        new ArcSegment
                        {
                            Size = new Size(values[0], values[1]),
                            RotationAngle = values[2],
                            IsLargeArc = values[3] != 0,
                            SweepDirection = values[4] != 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                            Point = At(5),
                        },
                        At(5));
                    break;
            }

            control = next;
            values.Clear();
        }

        return geometry;

        Point At(int i) => new(values[i], values[i + 1]);

        Point Add(PathSegment segment, Point end)
        {
            (figure ?? throw new FormatException("A path starts with M.")).Segments.Add(segment);
            return end;
        }
    }
}
