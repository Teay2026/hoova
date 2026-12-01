using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Windows.Foundation;

namespace Hoova.Views;

/// <summary>
/// « À propos de Hoova », as the Mac's standard About panel (StatusMenu.swift, AboutPanel): Hoova, the name, the version,
/// the credits of the Mac with the components of Windows, and the copyright. Windows has no such panel: the view is
/// drawn on the background of the engine's window, with the link that opens the full licenses, which macOS shows inside
/// the app. XAML needs the class to be public; its members stay internal. Interface thread only.
/// </summary>
public sealed partial class AboutView : UserControl
{
    private Action? _openLicenses;

    public AboutView()
    {
        InitializeComponent();

        // Until the icon of the app is drawn (step 5), Hoova itself, with the real phase of the moon.
        var hoova = new MascotView { Width = 72, Height = 72, MoonAge = MascotGeometry.MoonAge(DateTimeOffset.Now) };
        AutomationProperties.SetAccessibilityView(hoova, AccessibilityView.Raw);
        Icon.Children.Add(hoova);
        LicensesLink.Click += (_, _) => _openLicenses?.Invoke();
    }

    /// <summary>The size of the window's client area, in effective pixels: the content scrolls if a language needs more.</summary>
    internal static Size WindowSize => new(420, 520);

    /// <summary>
    /// What the window shows: the version of the package (« 0.1.0 »), the copyright of the app (« © 2026 … », as
    /// NSHumanReadableCopyright on the Mac), and what opens the full licenses kept in the package.
    /// </summary>
    internal void Show(string version, string copyright, Action openLicenses)
    {
        _openLicenses = openLicenses;
        VersionText.Text = AboutText.Version(version);

        License.Inlines.Clear();
        License.Inlines.Add(new Run { Text = AboutText.OpenSource });
        License.Inlines.Add(new LineBreak());
        License.Inlines.Add(new Run { Text = AboutText.NotUnderLicense });

        // « Gemma 4 » is a name: it is not translated.
        Model.Inlines.Clear();
        Model.Inlines.Add(new Run { Text = "Gemma 4", FontWeight = FontWeights.SemiBold });
        Model.Inlines.Add(new Run { Text = AboutText.Gemma });
        Disclaimer.Text = AboutText.AiDisclaimer;

        Components.Inlines.Clear();
        Components.Inlines.Add(new Run { Text = AboutText.BuiltWith, FontWeight = FontWeights.SemiBold });
        foreach (string component in AboutText.Components)
        {
            Components.Inlines.Add(new LineBreak());
            Components.Inlines.Add(new Run { Text = component });
        }

        LicensesText.Text = AboutText.Licenses;
        LicensesLink.Content = AboutText.ViewLicenses;
        CopyrightText.Text = copyright;
    }
}
