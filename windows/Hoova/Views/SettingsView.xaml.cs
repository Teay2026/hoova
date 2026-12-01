using Hoova.Core;
using Hoova.Gesture;
using Hoova.Settings;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Hoova.Views;

/// <summary>
/// The settings, as the Settings of Windows 11 (chosen on 27 November): cards on the background of the window, with the
/// header of the Mac (the logo, Hoova just to the right of its dot). The same settings as the Mac (SettingsWindow.swift),
/// with the keys of Windows: the double tap and a classic shortcut, the models of Hoova and an external one, the language
/// of the explanations, the opening at startup. Each choice counts at once, through <see cref="ISettingsActions"/>; the
/// dialogs are the view's (SettingsDialogs.cs). XAML needs the class to be public; its members stay internal, like
/// <see cref="SettingsState"/>. Interface thread only.
/// </summary>
public sealed partial class SettingsView : UserControl
{
    private static readonly TriggerKey[] Keys = [TriggerKey.Control, TriggerKey.LeftControl, TriggerKey.RightControl, TriggerKey.Shift];

    private ISettingsActions? _actions;
    private SettingsState _state = new();

    /// <summary>The view is showing a new state: its own controls do not call the actions back.</summary>
    private bool _updating;

    public SettingsView()
    {
        InitializeComponent();
        Header.Child = new WordmarkView(32, 34)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        TriggerChoice.SelectionChanged += (_, _) =>
        {
            if (!_updating && TriggerChoice.SelectedIndex >= 0)
            {
                _actions?.Trigger(Keys[TriggerChoice.SelectedIndex]);
            }
        };
        LanguageChoice.SelectionChanged += (_, _) =>
        {
            if (!_updating && LanguageChoice.SelectedIndex >= 0)
            {
                int index = LanguageChoice.SelectedIndex;
                _actions?.Language(index == 0 ? ExplanationLanguage.TextSetting : ExplanationLanguage.Choices[index - 1]);
            }
        };
        StartupSwitch.Toggled += (_, _) =>
        {
            if (!_updating)
            {
                _actions?.Startup(StartupSwitch.IsOn);
            }
        };

        // The moon of a model being prepared is mint in dark mode, violet in light mode.
        ActualThemeChanged += (_, _) => ShowModels(_state);
        ShowTexts();
    }

    /// <summary>The first time the window opens, with what the settings do.</summary>
    internal void Show(SettingsState state, ISettingsActions actions)
    {
        _actions = actions;
        ShowTexts();
        Update(state);
    }

    /// <summary>Each time something changes: a choice, a download that moves.</summary>
    internal void Update(SettingsState state)
    {
        _state = state;
        _updating = true;
        try
        {
            TriggerChoice.SelectedIndex = Array.IndexOf(Keys, state.TriggerKey);
            ShowShortcut(state.Shortcut);
            ShowModels(state);
            int language = ExplanationLanguage.Choices.ToList().IndexOf(state.Language);
            LanguageChoice.SelectedIndex = language < 0 ? 0 : language + 1;
            ShowStartup(state.Startup);
        }
        finally
        {
            _updating = false;
        }
    }

    private void ShowTexts()
    {
        _updating = true;
        try
        {
            ShortcutSection.Text = SettingsText.ShortcutSection;
            TriggerName.Text = SettingsText.DoubleTap;
            TriggerNote.Text = SettingsText.DoubleTapNote;
            TriggerChoice.Items.Clear();
            foreach (TriggerKey key in Keys)
            {
                TriggerChoice.Items.Add(SettingsText.Key(key));
            }

            AutomationProperties.SetName(TriggerChoice, SettingsText.DoubleTap);
            ShortcutName.Text = SettingsText.OrShortcut;
            ModelSection.Text = SettingsText.ModelSection;
            LanguageSection.Text = SettingsText.LanguageSection;
            LanguageName.Text = SettingsText.Language;
            LanguageChoice.Items.Clear();
            LanguageChoice.Items.Add(SettingsText.SameAsText);
            foreach (string code in ExplanationLanguage.Choices)
            {
                LanguageChoice.Items.Add(SettingsText.NativeName(code));
            }

            AutomationProperties.SetName(LanguageChoice, SettingsText.Language);
            StartupSection.Text = SettingsText.StartupSection;
            StartupName.Text = SettingsText.OpenAtStartup;
            AutomationProperties.SetName(StartupSwitch, SettingsText.OpenAtStartup);
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>The shortcut as keycaps, which records it again, and a button to remove it; or a button to record one.</summary>
    private void ShowShortcut(Shortcut? shortcut)
    {
        ShortcutControls.Children.Clear();
        if (shortcut is not { } current)
        {
            var record = new Button { Content = SettingsText.Record };
            record.Click += (_, _) => RecordShortcut();
            ShortcutControls.Children.Add(record);
            return;
        }

        var keys = new Button { Content = Keycaps(ShortcutKeys.Names(current.Modifiers, current.Key)), Padding = new Thickness(6, 4, 6, 4) };
        AutomationProperties.SetName(keys, string.Join(" + ", ShortcutKeys.Names(current.Modifiers, current.Key)));
        keys.Click += (_, _) => RecordShortcut();
        var remove = new Button { Content = new FontIcon { Glyph = "", FontSize = 12 }, Padding = new Thickness(9, 8, 9, 8) };
        AutomationProperties.SetName(remove, SettingsText.RemoveShortcut);
        ToolTipService.SetToolTip(remove, SettingsText.RemoveShortcut);
        remove.Click += (_, _) => _actions?.Shortcut(null);
        ShortcutControls.Children.Add(keys);
        ShortcutControls.Children.Add(remove);
    }

    private StackPanel Keycaps(IEnumerable<string> names)
    {
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (string name in names)
        {
            keys.Children.Add(new Border
            {
                Style = (Style)Resources["KeycapStyle"],
                Child = new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center },
            });
        }

        return keys;
    }

    /// <summary>
    /// The models of Hoova, each with its room on this PC (or to download) and what can be done with it; while one is
    /// prepared, its moon fills instead of a progress bar. Then the external model. No model is advised.
    /// </summary>
    private void ShowModels(SettingsState state)
    {
        Models.Children.Clear();
        foreach (LocalModel model in LocalModel.All)
        {
            Models.Children.Add(ModelCard(model, state));
        }

        Models.Children.Add(ExternalCard(state));
        if (!string.IsNullOrEmpty(state.Failure) && state.Preparing is null)
        {
            Models.Children.Add(new TextBlock
            {
                // The engine's sentences already say what to do (« Réessaie : il reprendra là où il en était »).
                Text = state.Failure,
                Style = (Style)Resources["FailureStyle"],
                Margin = new Thickness(1, 4, 0, 0),
            });
        }
    }

    private Border ModelCard(LocalModel model, SettingsState state)
    {
        bool preparing = state.Preparing == model.Id;
        bool here = state.Sizes.TryGetValue(model.Id, out long size);
        string note = preparing ? SettingsText.Preparing(state.Progress) : here ? SettingsText.OnThisPc(size) : SettingsText.ToDownload(model.Size);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (preparing)
        {
            Color moon = ActualTheme == ElementTheme.Dark
                ? ColorHelper.FromArgb(255, 0xC9, 0xF4, 0xDC)
                : ColorHelper.FromArgb(255, 0x92, 0x76, 0xE8);
            controls.Children.Add(new MoonProgressView(moon) { Width = 20, Height = 20, Value = state.Progress });
        }
        else if (state.Local == model.Id)
        {
            controls.Children.Add(new TextBlock { Text = SettingsText.InUse, Style = (Style)Resources["SoftStyle"] });
        }
        else
        {
            if (here)
            {
                var trash = new Button { Content = SettingsText.Trash };
                trash.Click += (_, _) => _actions?.Trash(model.Id);
                controls.Children.Add(trash);
            }

            var use = new Button { Content = here ? SettingsText.Use : SettingsText.Download };
            use.Click += (_, _) =>
            {
                if (here)
                {
                    _actions?.UseLocal(model.Id);
                }
                else
                {
                    ConfirmDownload(model);
                }
            };
            controls.Children.Add(use);
        }

        return Card(model.Name, note, controls);
    }

    private Border ExternalCard(SettingsState state)
    {
        var choose = new DropDownButton { Content = SettingsText.Choose, VerticalAlignment = VerticalAlignment.Center };
        var providers = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (Provider provider in Providers.All)
        {
            var item = new MenuFlyoutItem { Text = provider.Name() };
            item.Click += (_, _) => AskForKey(provider);
            providers.Items.Add(item);
        }

        choose.Flyout = providers;
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        string note = SettingsText.ExternalNote;
        if (state.Remote is { } remote)
        {
            note = $"{remote.Name()}, {state.RemoteModel ?? remote.DefaultModel()}";
            controls.Children.Add(new TextBlock { Text = SettingsText.InUse, Style = (Style)Resources["SoftStyle"] });
        }

        controls.Children.Add(choose);
        return Card(SettingsText.External, note, controls);
    }

    private Border Card(string name, string note, UIElement controls)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock { Text = note, Style = (Style)Resources["NoteStyle"] });
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn((FrameworkElement)controls, 1);
        grid.Children.Add(text);
        grid.Children.Add(controls);
        return new Border { Style = (Style)Resources["CardStyle"], Child = grid };
    }

    /// <summary>The switch of Windows, with its own « Activé » and « Désactivé ». Off in Windows, or by a policy, only Windows changes it.</summary>
    private void ShowStartup(StartupState startup)
    {
        StartupSwitch.IsOn = startup == StartupState.On;
        StartupSwitch.IsEnabled = startup is StartupState.On or StartupState.Off;
        string? note = startup switch
        {
            StartupState.OffInWindows => SettingsText.OffInWindows,
            StartupState.ByPolicy => SettingsText.ByPolicy,
            _ => null,
        };
        StartupNote.Text = note ?? "";
        StartupNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
