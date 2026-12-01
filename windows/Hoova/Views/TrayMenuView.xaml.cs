using Hoova.Tray;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;

namespace Hoova.Views;

/// <summary>
/// The menu of the icon, as on the Mac (StatusMenu.swift): the header (Hoova, the logo and the reminder of the gesture),
/// then « Terminer l'installation… » while the welcome is not finished, the model and its state, « À propos de Hoova »,
/// « Paramètres… », « Signaler un problème… » (Windows only) and « Quitter Hoova ». A click, Enter or Space on a line calls its action; the arrows go from line to
/// line, round, as in the menus of Windows. Its background is transparent: the window gives it the acrylic, the rounded
/// corners and the shadow of the menus of Windows 11. XAML needs the class to be public; its members stay internal, like
/// <see cref="TrayMenuState"/>. Interface thread only.
/// </summary>
public sealed partial class TrayMenuView : UserControl
{
    /// <summary>The lines that do something, from top to bottom.</summary>
    private readonly List<Button> _buttons = [];

    public TrayMenuView()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    /// <summary>Fills the lines for this state. Each time the menu opens.</summary>
    internal void Show(TrayMenuState state, ITrayMenuActions actions)
    {
        Reminder.Text = TrayMenuText.Reminder(state.Gesture);
        Lines.Children.Clear();
        _buttons.Clear();
        if (state.SetupPending)
        {
            Lines.Children.Add(Line(TrayMenuText.FinishSetup, actions.FinishSetup));
        }

        Lines.Children.Add(ModelLine(state, actions));
        Lines.Children.Add(Line(TrayMenuText.About, actions.About, state.CanOpenAbout));
        Lines.Children.Add(Line(TrayMenuText.Settings, actions.Settings, state.CanOpenSettings));
        Lines.Children.Add(Line(TrayMenuText.ReportProblem, actions.ReportProblem));
        Lines.Children.Add(new Rectangle { Style = (Style)Resources["SeparatorStyle"] });
        Lines.Children.Add(Line(TrayMenuText.Quit, actions.Quit));
    }

    /// <summary>Opened from the keyboard: the first line that does something takes the focus.</summary>
    internal void FocusFirstLine() => _buttons.FirstOrDefault(button => button.IsEnabled)?.Focus(FocusState.Keyboard);

    private Button Line(string text, Action action, bool enabled = true) => Button(new TextBlock { Text = text }, text, action, enabled);

    private Button Button(UIElement content, string name, Action action, bool enabled)
    {
        var button = new Button
        {
            Content = content,
            Style = (Style)Resources["LineStyle"],
            IsEnabled = enabled,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        _buttons.Add(button);
        return button;
    }

    /// <summary>
    /// The model and its state, in grey at the right, as the status lines of the Mac; the reason of a failure under it.
    /// Without a model, the line offers to choose one; otherwise it only says how the model is.
    /// </summary>
    private UIElement ModelLine(TrayMenuState state, ITrayMenuActions actions)
    {
        string name = state.ModelName is not { } model
            ? TrayMenuText.Model
            : state.RemoteModel ? TrayMenuText.RemoteModel(model) : TrayMenuText.LocalModel(model);
        string status = state.ModelName is null
            ? TrayMenuText.Missing
            : state.ModelStatus switch
            {
                ModelStatus.Loading => TrayMenuText.Loading,
                ModelStatus.Ready => TrayMenuText.Ready,
                ModelStatus.Missing => TrayMenuText.Missing,
                _ => TrayMenuText.Unavailable,
            };

        var line = new Grid { ColumnSpacing = 12 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
        if (state.ModelStatus == ModelStatus.Failed && !string.IsNullOrEmpty(state.ModelFailure))
        {
            title.Children.Add(new TextBlock
            {
                Text = state.ModelFailure,
                FontSize = 12,
                LineHeight = 16,
                Margin = new Thickness(0, 1, 0, 0),
                MaxLines = 2,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Style = (Style)Resources["SecondaryStyle"],
            });
        }

        var value = new TextBlock { Text = status, VerticalAlignment = VerticalAlignment.Center, Style = (Style)Resources["SecondaryStyle"] };
        Grid.SetColumn(value, 1);
        line.Children.Add(title);
        line.Children.Add(value);

        string spoken = $"{name}, {status}";
        if (state.ModelName is null)
        {
            return Button(line, spoken, actions.FinishSetup, enabled: true);
        }

        var row = new Border { Style = (Style)Resources["StatusStyle"], Child = line };
        AutomationProperties.SetName(row, spoken);
        return row;
    }

    /// <summary>Up and down go from line to line and around; Home and End to the first and the last.</summary>
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        List<Button> lines = _buttons.Where(button => button.IsEnabled).ToList();
        if (lines.Count == 0 || e.Key is not (VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End))
        {
            return;
        }

        int current = lines.FindIndex(button => button.FocusState != FocusState.Unfocused);
        int next = e.Key switch
        {
            VirtualKey.Home => 0,
            VirtualKey.End => lines.Count - 1,
            VirtualKey.Up => current < 0 ? lines.Count - 1 : current - 1,
            _ => current + 1,
        };
        lines[((next % lines.Count) + lines.Count) % lines.Count].Focus(FocusState.Keyboard);
        e.Handled = true;
    }
}
