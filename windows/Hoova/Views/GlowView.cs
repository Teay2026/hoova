using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Hoova.Views;

/// <summary>
/// At the double Ctrl, the word read lights up a moment on the screen (Glow.swift on the Mac): one sees at once what Hoova
/// read. A lavender light as close to its letters as can be, for 200 ms, then it fades. The view only draws: the engine
/// puts it in a transparent window above everything, which lets the clicks through and never takes the focus, over the
/// word grown by <see cref="Room"/> on every side, and hides it after 0.5 s. Interface thread only.
/// </summary>
internal sealed partial class GlowView : UserControl
{
    /// <summary>The room around the word, in effective pixels: the window of the glow is the word plus this, on every side.</summary>
    internal const double Room = 8;

    /// <summary>How long the window of the glow stays, in seconds: the light has faded by then.</summary>
    internal const double Duration = 0.5;

    private readonly Rectangle _light = new()
    {
        RadiusX = 3,
        RadiusY = 3,
        Opacity = 0,
        Fill = new SolidColorBrush(ColorHelper.FromArgb((byte)Math.Round(0.42 * 255), 0xB8, 0xA1, 0xEE)),
    };

    public GlowView()
    {
        IsHitTestVisible = false;
        IsTabStop = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        var canvas = new Canvas();
        canvas.Children.Add(_light);
        Content = canvas;
    }

    /// <summary>
    /// Lights up the word, in the view's coordinates (effective pixels): with the window placed as said above, the word is at
    /// (<see cref="Room"/>, <see cref="Room"/>). It rises in 60 ms, stays 140 ms and fades in 200 ms; with the animations of
    /// Windows off, it stays lit until the window goes.
    /// </summary>
    internal void Show(Rect word)
    {
        _light.Width = word.Width + 2;
        _light.Height = word.Height;
        Canvas.SetLeft(_light, word.X - 1);
        Canvas.SetTop(_light, word.Y);
        var flash = new DoubleAnimationUsingKeyFrames();
        if (new UISettings().AnimationsEnabled)
        {
            flash.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.Zero), Value = 0 });
            flash.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.06)), Value = 1 });
            flash.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.2)), Value = 1 });
            flash.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.4)), Value = 0 });
        }
        else
        {
            flash.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.Zero), Value = 1 });
        }

        Storyboard.SetTarget(flash, _light);
        Storyboard.SetTargetProperty(flash, "Opacity");
        var board = new Storyboard();
        board.Children.Add(flash);
        board.Begin();
    }
}
