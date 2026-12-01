// All rights reserved. Not covered by the MIT license: see TRADEMARKS.md.
//
// The logo « hoova. », with Hoova standing just to the right of its dot (PerchedWordmark in Mascot.swift).

using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Hoova.Views;

/// <summary>
/// « hoova. » in Nunito black, the dot in Hoova violet, the rest of the color of the text. Hoova stands just to the right of
/// the dot, its feet on the line of the letters: never on the dot (the user's rule, as on the site and the Mac).
/// </summary>
internal sealed partial class WordmarkView : UserControl
{
    /// <summary>Where the line of the letters is, from the top of the text, for Nunito: its ascent, in ems.</summary>
    private const double Ascent = 1.011;

    /// <param name="ink">The color of the word; without it, the color of the text of the theme.</param>
    /// <param name="before">
    /// Words before the logo, in Nunito bold, on the same line (« Salut, je suis hoova. »). In the same text as the logo, so
    /// that their last space stays: XAML drops a space at the end of a text.
    /// </param>
    public WordmarkView(double size, double mascot, Brush? ink = null, string? before = null)
    {
        IsTabStop = false;
        var logo = new TextBlock
        {
            FontFamily = new FontFamily("ms-appx:///Assets/Fonts/Nunito.ttf#Nunito"),
            FontSize = size,
            FontWeight = FontWeights.Black,
            VerticalAlignment = VerticalAlignment.Top,
        };
        if (ink is not null)
        {
            logo.Foreground = ink;
        }

        if (before is not null)
        {
            logo.Inlines.Add(new Run { Text = before, FontWeight = FontWeights.Bold });
        }

        // The logo is not translated.
        logo.Inlines.Add(new Run { Text = "hoova", CharacterSpacing = -60 });
        logo.Inlines.Add(new Run
        {
            Text = ".",
            CharacterSpacing = -60,
            Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0xB8, 0xA1, 0xEE)),
        });
        Mascot = new MascotView
        {
            Width = mascot,
            Height = mascot,
            MoonAge = MascotGeometry.MoonAge(DateTimeOffset.Now),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0.12 * size, (Ascent * size) - mascot, 0, 0),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(logo);
        row.Children.Add(Mascot);
        Content = row;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, before is null ? "Hoova" : before + "hoova.");
    }

    /// <summary>Hoova, standing by the dot: its eyes follow the pointer in the welcome window.</summary>
    public MascotView Mascot { get; }
}
