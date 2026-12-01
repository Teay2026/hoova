using System.Diagnostics;
using System.Globalization;
using Hoova.Card;
using Hoova.Core;
using Hoova.Gesture;
using Hoova.Settings;
using Hoova.Setup;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using VirtualKey = Windows.System.VirtualKey;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Hoova.Views;

/// <summary>
/// The four screens of the welcome, as on the Mac (SetupWindow.swift): each is built when its step comes, then refreshed in
/// place, so that what is typed or picked there stays.
/// </summary>
public sealed partial class SetupView
{
    private static readonly TriggerKey[] TriggerKeys = [TriggerKey.Control, TriggerKey.LeftControl, TriggerKey.RightControl, TriggerKey.Shift];

    /// <summary>The explanation of « key rate » in each language of Hoova, written ahead: no model runs in the preview.</summary>
    private static readonly Dictionary<string, string> Answers = new()
    {
        ["en"] = "Here, the key rate is the interest rate at which the ECB lends money to banks. Raising it makes loans more expensive.",
        ["fr"] = "Ici, le taux directeur est le taux auquel la BCE prête de l'argent aux banques. Le relever rend les crédits plus chers.",
        ["es"] = "Aquí, el tipo de interés oficial es el tipo al que el BCE presta dinero a los bancos. Subirlo encarece los préstamos.",
        ["de"] = "Hier ist der Leitzins der Zinssatz, zu dem die EZB den Banken Geld leiht. Steigt er, werden Kredite teurer.",
        ["it"] = "Qui il tasso di riferimento è il tasso al quale la BCE presta denaro alle banche. Alzarlo rende i prestiti più cari.",
        ["pt"] = "Aqui, a taxa diretora é a taxa a que o BCE empresta dinheiro aos bancos. Subi-la torna os empréstimos mais caros.",
        ["zh-Hans"] = "这里的基准利率，是欧洲央行向银行放贷的利率。提高它，贷款就会变贵。",
        ["ja"] = "ここでの政策金利とは、欧州中央銀行が銀行にお金を貸すときの金利です。引き上げると、ローンが高くなります。",
    };

    /// <summary>« taux directeur », explained in English.</summary>
    private const string FrenchInEnglish =
        "Here, the taux directeur (key rate) is the interest rate at which the ECB lends money to banks. Raising it makes loans more expensive.";

    private static readonly (string Code, string Before, string Term, string After) EnglishSample =
        ("en", "The ECB raised its ", "key rate", " again.");

    /// <summary>With « Always in English », the sentence read is in French: otherwise the preview would show no change.</summary>
    private static readonly (string Code, string Before, string Term, string After) FrenchSample =
        ("fr", "La BCE a encore relevé son ", "taux directeur", ".");

    // The first screen.
    private readonly List<Keycap> _caps = [];
    private readonly List<(ToggleButton Pill, TriggerKey Key, SolidColorBrush Fill, SolidColorBrush Hover, SolidColorBrush Ink)> _pills = [];
    private TextBlock? _welcomeNote;
    private TextBlock? _knock;
    private Border? _powerToys;

    // The model screen. The pick, the provider and what is typed stay while the window lives.
    private readonly List<ModelCard> _cards = [];
    private StackPanel? _zone;
    private string? _zoneShown;
    private bool _picked;
    private string? _pick;
    private Provider _provider = Provider.Gemini;
    private StackPanel? _remote;
    private Panel? _remoteHolder;
    private ComboBox? _providers;
    private PasswordBox? _key;
    private TextBox? _ollama;
    private TextBlock? _remoteStatus;
    private bool _checking;
    private string? _remoteError;

    // The language screen.
    private RadioButton? _followsText;
    private RadioButton? _always;
    private ComboBox? _languages;
    private bool _choosing;

    /// <summary>The group of the two choices: its own for each view, or two windows would share one choice.</summary>
    private readonly string _languageGroup = "SetupLanguage" + Guid.NewGuid().ToString("N");
    private string? _fixedLanguage;
    private StackPanel? _preview;
    private TextBlock? _sentence;
    private Run? _term;
    private bool _placeCard;
    private CardView? _card;
    private string? _answer;
    private Grid? _download;
    private string? _downloadShown;
    private MoonProgressView? _downloadMoon;
    private TextBlock? _downloadTitle;
    private TextBlock? _downloadDetail;
    private readonly List<(long Time, double Value)> _samples = [];

    // The trial.
    private readonly List<Run> _sentences = [];
    private TextBlock? _trialTitle;
    private TextBlock? _trialSubtitle;
    private TextBlock? _hint;
    private RichTextBlock? _book;
    private Canvas? _dots;
    private Border? _waiting;
    private MoonProgressView? _waitingMoon;
    private TextBlock? _waitingText;
    private SittingMascotView? _sitter;
    private bool? _sitterAway;
    private CheckBox? _startup;
    private bool _launchAtLogin = true;

    /// <summary>The pieces of the screen that goes away; what the user chose or typed stays.</summary>
    private void ForgetScreen()
    {
        _caps.Clear();
        _pills.Clear();
        _welcomeNote = _knock = null;
        _powerToys = null;
        _cards.Clear();
        _zone = null;
        _zoneShown = null;
        _followsText = _always = null;
        _languages = null;
        _preview = null;
        _sentence = null;
        _term = null;
        _card = null;
        _answer = null;
        _download = null;
        _downloadShown = null;
        _downloadMoon = null;
        _downloadTitle = _downloadDetail = null;
        _sentences.Clear();
        _trialTitle = _trialSubtitle = _hint = _waitingText = null;
        _book = null;
        _dots = null;
        _waiting = null;
        _waitingMoon = null;
        _sitter = null;
        _sitterAway = null;
        _startup = null;
    }

    // The first screen: Hoova asleep on the title, then awake by the dot of « hoova. », and the key of the gesture.

    private StackPanel WelcomePage()
    {
        string key = SettingsText.Key(_state.TriggerKey);
        var screen = new StackPanel { Margin = new Thickness(0, 42, 0, 0) };
        if (!Awake)
        {
            // « Chut… je dors encore »: Hoova lies on the title, asleep, and its z rise.
            var title = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
            title.Children.Add(Title(SetupText.Sleeping, 28));
            var hoova = new MascotView
            {
                Width = 50,
                Height = 50,
                Mood = MascotMood.Sleepy,
                MoonAge = MascotGeometry.MoonAge(DateTimeOffset.Now),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform { Angle = -84 },
            };
            var sleeper = new Grid
            {
                Width = 50,
                Height = 50,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -34, 6, 0),
                IsHitTestVisible = false,
            };
            sleeper.Children.Add(hoova);
            sleeper.Children.Add(Z(13, 10, -8));
            sleeper.Children.Add(Z(9, 18, -18));
            title.Children.Add(sleeper);
            Live(hoova);
            SetHoova(hoova, new TranslateTransform());
            screen.Children.Add(title);
            screen.Children.Add(_welcomeNote = Subtitle(SetupText.WakeMe(key)));
            screen.Children.Add(Keycaps(key));
            screen.Children.Add(_knock = Hint(SetupText.Knock(key), 12));
        }
        else
        {
            // « Salut, je suis hoova. »: Hoova stands just to the right of the dot, as in the logo.
            var wordmark = new WordmarkView(28, 40, Brush(_palette.Ink), SetupText.Hello) { HorizontalAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetHeadingLevel(wordmark, AutomationHeadingLevel.Level1);
            var hop = new TranslateTransform();
            wordmark.Mascot.RenderTransform = hop;
            Live(wordmark.Mascot);
            SetHoova(wordmark.Mascot, hop);
            screen.Children.Add(wordmark);
            screen.Children.Add(_welcomeNote = Subtitle(SetupText.HowToCall(key)));
            screen.Children.Add(Keycaps(key));
            var pick = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 22, 0, 0),
            };
            pick.Children.Add(new TextBlock
            {
                Text = SetupText.OtherKey,
                FontSize = 12.5,
                Foreground = Brush(_palette.Secondary),
                VerticalAlignment = VerticalAlignment.Center,
            });
            pick.Children.Add(Pills());
            screen.Children.Add(pick);
            screen.Children.Add(SettingsLink());
            screen.Children.Add(_powerToys = Info(SetupText.PowerToys));
        }

        RefreshWelcome();
        return screen;
    }

    private void RefreshWelcome()
    {
        string key = SettingsText.Key(_state.TriggerKey);
        if (_welcomeNote is not null)
        {
            _welcomeNote.Text = Awake ? SetupText.HowToCall(key) : SetupText.WakeMe(key);
        }

        if (_knock is not null)
        {
            _knock.Text = SetupText.Knock(key);
        }

        foreach ((ToggleButton pill, TriggerKey pillKey, SolidColorBrush fill, SolidColorBrush hover, SolidColorBrush ink) in _pills)
        {
            bool on = pillKey == _state.TriggerKey;
            pill.IsChecked = on;
            fill.Color = on ? _palette.Main : Colors.Transparent;
            hover.Color = on ? Alpha(_palette.Main, 0.88) : Alpha(_palette.Ink, 0.08);
            ink.Color = on ? _palette.OnMain : _palette.Ink;
        }

        if (_powerToys is not null)
        {
            // Find My Mouse takes the double left Ctrl: the right one, or Shift, leaves it alone.
            bool conflict = _state.PowerToysConflict && _state.TriggerKey is TriggerKey.Control or TriggerKey.LeftControl;
            _powerToys.Visibility = conflict ? Visibility.Visible : Visibility.Collapsed;
        }

        RefreshKeycaps();
    }

    private TextBlock Z(double size, double x, double y) => new()
    {
        Text = "z",
        FontFamily = Rounded,
        FontWeight = FontWeights.Bold,
        FontSize = size,
        Foreground = Brush(Iris),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        RenderTransform = new TranslateTransform { X = x, Y = y },
    };

    /// <summary>The gesture in the sky: twice the key, lit at each tap.</summary>
    private StackPanel Keycaps(string key)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 22,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 24, 0, 6),
        };
        AutomationProperties.SetAccessibilityView(row, AccessibilityView.Raw);
        _caps.Clear();
        for (int i = 0; i < 2; i++)
        {
            var label = new TextBlock
            {
                Text = key,
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var face = new Border
            {
                MinWidth = 84,
                Height = 64,
                Padding = new Thickness(16, 0, 16, 0),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 3),
                Child = label,
            };
            var edge = new Border { CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 3, 0, 0), Background = Brush(_palette.Line) };
            var halo = new Rectangle { Margin = new Thickness(-24), Fill = Halo(), Opacity = 0, IsHitTestVisible = false };
            var cap = new Grid();
            cap.Children.Add(halo);
            cap.Children.Add(edge);
            cap.Children.Add(face);
            row.Children.Add(cap);
            _caps.Add(new Keycap(face, label, halo));
        }

        RefreshKeycaps();
        return row;
    }

    private void RefreshKeycaps()
    {
        int lit = Awake ? 2 : _lit;
        string key = SettingsText.Key(_state.TriggerKey);
        for (int i = 0; i < _caps.Count; i++)
        {
            (Border face, TextBlock label, Rectangle halo) = _caps[i];
            bool on = i < lit;
            label.Text = key;
            label.Foreground = Brush(on ? _palette.OnMain : _palette.Ink);
            face.Background = Brush(on ? _palette.Main : _palette.Glass);
            face.BorderBrush = Brush(on ? Colors.Transparent : _palette.Line);
            halo.Opacity = on ? 1 : 0;
        }
    }

    /// <summary>The mint light around a lit key.</summary>
    private static RadialGradientBrush Halo()
    {
        var brush = new RadialGradientBrush { FallbackColor = Colors.Transparent };
        brush.GradientStops.Add(new GradientStop { Offset = 0.45, Color = Alpha(Mint, 0.55) });
        brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Alpha(Mint, 0) });
        return brush;
    }

    /// <summary>« Une autre touche ? »: the keys of the double tap, side by side, the one in use filled like the main button.</summary>
    private Border Pills()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var clear = new SolidColorBrush(Colors.Transparent);
        foreach (TriggerKey key in TriggerKeys)
        {
            var fill = new SolidColorBrush();
            var hover = new SolidColorBrush();
            var ink = new SolidColorBrush();
            var pill = new ToggleButton
            {
                Content = SettingsText.Key(key),
                FontSize = 12,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(10, 3, 10, 4),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(0),
                Background = fill,
                Foreground = ink,
            };
            Paint(pill, "ToggleButton", fill, hover, ink, clear);
            pill.Click += (_, _) =>
            {
                pill.IsChecked = true;
                if (_state.TriggerKey != key)
                {
                    _actions?.SetTrigger(key);
                }
            };
            row.Children.Add(pill);
            _pills.Add((pill, key, fill, hover, ink));
        }

        Border group = Glass(row, 8);
        group.Padding = new Thickness(2);
        AutomationProperties.SetName(group, SetupText.TriggerChoice);
        return group;
    }

    /// <summary>« Tu pourras aussi choisir un raccourci dans les paramètres. », the last word opening the settings.</summary>
    private TextBlock SettingsLink()
    {
        string text = SetupText.ShortcutInSettings;
        string word = SetupText.SettingsWord;
        var note = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Brush(_palette.Secondary),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };
        int at = text.IndexOf(word, StringComparison.Ordinal);
        if (at < 0)
        {
            note.Text = text;
            return note;
        }

        note.Inlines.Add(new Run { Text = text[..at] });
        var link = new Hyperlink { Foreground = Brush(_palette.Ink) };
        link.Inlines.Add(new Run { Text = word });
        link.Click += (_, _) => _actions?.OpenSettings();
        note.Inlines.Add(link);
        note.Inlines.Add(new Run { Text = text[(at + word.Length)..] });
        return note;
    }

    /// <summary>A word to know, on glass, with the sign of information of Windows.</summary>
    private Border Info(string text)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SolidColorBrush ink = Brush(_palette.Ink);
        grid.Children.Add(new FontIcon
        {
            Glyph = ((char)0xE946).ToString(),
            FontSize = 14,
            Foreground = ink,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 0, 0),
        });
        var words = new TextBlock { Text = text, FontSize = 12, Foreground = ink, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        Border box = Glass(grid, 8);
        box.Padding = new Thickness(12, 10, 12, 10);
        box.MaxWidth = 470;
        box.Margin = new Thickness(0, 14, 0, 0);
        box.HorizontalAlignment = HorizontalAlignment.Center;
        return box;
    }

    // The model: three cards, Hoova standing on the one picked; under them, where it comes from, or the external fields.

    private StackPanel ModelPage()
    {
        if (!_picked)
        {
            // None picked ahead, except the one already set: Hoova comes out of the card that is picked.
            _picked = true;
            _pick = _state.Local ?? (_state.Remote is null ? null : Remote);
            _provider = _state.Remote ?? Provider.Gemini;
        }

        var screen = new StackPanel();
        screen.Children.Add(Title(SetupText.ModelTitle));
        screen.Children.Add(Subtitle(SetupText.ModelNote));
        var cards = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, 14 + 32, 0, 0) };
        string[] ids = [.. LocalModel.All.Select(model => model.Id), Remote];
        for (int i = 0; i < ids.Length; i++)
        {
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid cell = ModelCell(ids[i]);
            Grid.SetColumn(cell, i);
            cards.Children.Add(cell);
        }

        screen.Children.Add(cards);
        _zone = new StackPanel { MinHeight = 48, Margin = new Thickness(0, 10, 0, 0) };
        screen.Children.Add(_zone);
        screen.Children.Add(new TextBlock
        {
            Text = SetupText.AiDisclaimer,
            FontSize = 11.5,
            Foreground = Brush(_palette.Secondary),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 470,
            Margin = new Thickness(0, 8, 0, 0),
        });
        RefreshModel(animated: false);
        return screen;
    }

    /// <summary>A model, as a star of the sky: the full moon (E4B), the quarter (E2B) or the clouds, with what to know.</summary>
    private Grid ModelCell(string id)
    {
        LocalModel? model = LocalModel.FromId(id);
        string name = model?.Name ?? SetupText.External;
        string tagline = model is null ? SetupText.ExternalTagline : SetupText.Tagline(model);
        var fill = new SolidColorBrush();
        var hover = new SolidColorBrush(_palette.Selected);
        var edge = new SolidColorBrush();
        SolidColorBrush ink = Brush(_palette.Ink);
        var facts = new StackPanel { Spacing = 5, Margin = new Thickness(0, 9, 0, 0) };
        var content = new StackPanel();
        var sky = new Grid { Height = 44 };
        sky.Children.Add(Celestial(id));
        content.Children.Add(sky);
        content.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ink,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        });
        content.Children.Add(new TextBlock
        {
            Text = tagline,
            FontSize = 12,
            FontStyle = Windows.UI.Text.FontStyle.Italic,
            Foreground = Brush(_palette.Secondary),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 1, 0, 0),
        });
        content.Children.Add(facts);
        var button = new ToggleButton
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Background = fill,
            BorderBrush = edge,
            Foreground = ink,
        };
        Paint(button, "ToggleButton", fill, hover, ink, edge);
        AutomationProperties.SetName(button, $"{name}, {tagline}");
        button.Click += (_, _) =>
        {
            _pick = id;
            _remoteError = null;
            RefreshModel(animated: true);
        };

        // Standing on the card picked. For another one, it slips behind this one, then comes out of the new one.
        var drop = new TranslateTransform { Y = 36 * 1.05 };
        var hop = new TranslateTransform();
        var moves = new TransformGroup();
        moves.Children.Add(drop);
        moves.Children.Add(hop);
        var hoova = new MascotView { Width = 36, Height = 36, MoonAge = MascotGeometry.MoonAge(DateTimeOffset.Now), RenderTransform = moves };
        var perch = new Grid
        {
            Width = 36,
            Height = 36,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -36, 14, 0),
            IsHitTestVisible = false,
            Clip = new RectangleGeometry { Rect = new Rect(-36, -36, 108, 72) },
        };
        perch.Children.Add(hoova);
        Live(hoova);
        var cell = new Grid();
        cell.Children.Add(button);
        cell.Children.Add(perch);
        _cards.Add(new ModelCard(id, button, fill, edge, facts, hoova, drop, hop));
        return cell;
    }

    private void RefreshModel(bool animated)
    {
        _hoova = null;
        _hop = null;
        foreach (ModelCard card in _cards)
        {
            bool on = card.Id == _pick;
            card.Button.IsChecked = on;
            card.Fill.Color = on ? _palette.Selected : _palette.Glass;
            card.Edge.Color = on ? Iris : _palette.Line;
            card.Button.BorderThickness = new Thickness(on ? 1.5 : 1);
            card.Hoova.Mood = _state.Failure is null ? MascotMood.Happy : MascotMood.Lost;
            card.Facts.Children.Clear();
            foreach ((string text, bool warning) in Facts(card.Id))
            {
                card.Facts.Children.Add(new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brush(warning ? _palette.Warn : _palette.Ink),
                });
            }

            if (card.Standing != on)
            {
                // It hides in 0.3 s; the other one comes out once it is gone, so that there is only ever one on the screen.
                double time = animated && _animations && card.Standing is not null ? 0.3 : 0;
                card.Standing = on;
                To(card.Drop, "Y", on ? 0 : 36 * 1.05, time, on && time > 0 ? 0.55 : 0, new CubicEase { EasingMode = EasingMode.EaseInOut });
            }

            if (on)
            {
                SetHoova(card.Hoova, card.Hop);
            }
        }

        RefreshZone();
        RefreshModelButton();
    }

    /// <summary>Room, memory, speed, accuracy, privacy and cost of each model (LocalChoice.facts on the Mac), without advice.</summary>
    private List<(string Text, bool Warning)> Facts(string id)
    {
        if (LocalModel.FromId(id) is not { } model)
        {
            return
            [
                (SetupText.NothingToDownload, false), (SetupText.NextToNothing, false), (SetupText.DependsOnConnection, false),
                (SetupText.VeryAccurate, false), (SetupText.GoesToProvider, false), (SetupText.DependsOnProvider, false),
            ];
        }

        ModelFacts facts = model.Facts;
        string place = _state.Ready.Contains(id) ? SetupText.OnYourPc(facts.Disk)
            : _state.Started.TryGetValue(id, out double started) ? SetupText.Started(facts.Download, started)
            : SetupText.ToDownload(facts.Download);

        // E4B on a PC of less than 16 GB: it takes a lot of its memory.
        bool heavy = id == LocalModel.E4B.Id && _state.Memory > 0 && SetupText.Gigabytes(_state.Memory) < 16;
        return
        [
            (place, false),
            (heavy ? SetupText.Heavy(facts.Memory, _state.Memory) : SetupText.FreedWhenIdle(facts.Memory), heavy),
            (SetupText.FirstWord(facts.FirstWord), false),
            (id == LocalModel.E4B.Id ? SetupText.MostAccurate : SetupText.MoreMistakes, false),
            (SetupText.StaysOnPc, false),
            (SetupText.Free, false),
        ];
    }

    /// <summary>The stars of the models, drawn like Hoova's moon: a full moon and its craters, a first quarter, a cloud.</summary>
    private Canvas Celestial(string id)
    {
        Color rim = _palette.Dark ? Alpha(Mint, 0.35) : Alpha(Night, 0.22);
        Color light = _palette.Dark ? Cream : Hex(0xFFF3D1);
        var sky = new Canvas { Width = 42, Height = 42, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetAccessibilityView(sky, AccessibilityView.Raw);
        if (id == LocalModel.E4B.Id)
        {
            sky.Children.Add(Disc(2, 2, 38, Alpha(rim, 0.5), null, 0));
            sky.Children.Add(Disc(7, 7, 28, light, rim, 1));
            Color crater = Alpha(Night, _palette.Dark ? 0.13 : 0.08);
            sky.Children.Add(Disc(12.8, 13.8, 6.4, crater, null, 0));
            sky.Children.Add(Disc(22.7, 23.7, 4.6, crater, null, 0));
            sky.Children.Add(Disc(24.4, 12.4, 3.2, crater, null, 0));
        }
        else if (id == LocalModel.E2B.Id)
        {
            sky.Children.Add(Disc(7, 7, 28, Colors.Transparent, rim, 1.2));
            sky.Children.Add(new Path { Data = SvgPath.Parse("M21,7 A14,14 0 0 1 21,35 Z"), Fill = Brush(light), Stroke = Brush(rim), StrokeThickness = 1 });
        }
        else
        {
            // Three round puffs on a flat bottom, as the union of the Mac's circles.
            sky.Children.Add(new Path
            {
                Data = SvgPath.Parse("M15,31 A7,7 0 0 1 14.216,17.045 A9,9 0 0 1 31.994,19.342 A6,6 0 0 1 30,31 Z"),
                Fill = Brush(_palette.Dark ? Alpha(Cream, 0.85) : Colors.White),
                Stroke = Brush(rim),
                StrokeThickness = 0.8,
            });
        }

        return sky;
    }

    private static Ellipse Disc(double x, double y, double size, Color fill, Color? stroke, double thickness)
    {
        var disc = new Ellipse { Width = size, Height = size, Fill = Brush(fill) };
        if (stroke is { } line)
        {
            disc.Stroke = Brush(line);
            disc.StrokeThickness = thickness;
        }

        Canvas.SetLeft(disc, x);
        Canvas.SetTop(disc, y);
        return disc;
    }

    /// <summary>Under the cards: where the model comes from and the room it needs, or the fields of the external model.</summary>
    private void RefreshZone()
    {
        if (_zone is null)
        {
            return;
        }

        if (_pick == Remote)
        {
            if (_zoneShown != Remote)
            {
                _zone.Children.Clear();
                StackPanel fields = RemoteFields();
                _zone.Children.Add(fields);
                _remoteHolder = _zone;
                _zoneShown = Remote;
            }

            RefreshRemote();
            return;
        }

        UIElement? content = null;
        string shown = "";
        if (LocalModel.FromId(_pick) is { } model)
        {
            if (_state.Ready.Contains(model.Id))
            {
                shown = SetupText.AlreadyHere;
                content = Note(shown);
            }
            else if (_state.Failure is { } failure && _state.Local == model.Id)
            {
                shown = "!" + failure;
                content = Warning(failure, SetupText.TryAgain, () => _actions?.Retry());
            }
            else if (_state.Local != model.Id && !Roomy(model))
            {
                shown = "!" + SetupText.NeedsSpace(SpaceNeeded(model), _state.FreeSpace);
                content = Warning(shown[1..]);
            }
            else
            {
                shown = SetupText.FromHuggingFace(model, _state.FreeSpace);
                content = Note(shown);
            }
        }

        if (shown == _zoneShown)
        {
            return;
        }

        _zoneShown = shown;
        _zone.Children.Clear();
        if (_remoteHolder == _zone)
        {
            _remoteHolder = null;
        }

        if (content is not null)
        {
            _zone.Children.Add(content);
        }
    }

    private TextBlock Note(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = Brush(_palette.Secondary),
        TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>The provider, then the key (or the model, for Ollama), and a line that says what happens to them.</summary>
    private StackPanel RemoteFields()
    {
        if (_remote is null)
        {
            _providers = new ComboBox { MinWidth = 160, VerticalAlignment = VerticalAlignment.Center };
            foreach (Provider provider in Providers.All)
            {
                _providers.Items.Add(provider.Name());
            }

            _providers.SelectionChanged += (_, _) =>
            {
                if (_providers.SelectedIndex >= 0 && Providers.All[_providers.SelectedIndex] != _provider)
                {
                    _provider = Providers.All[_providers.SelectedIndex];
                    _remoteError = null;
                    RefreshRemote();
                    RefreshModelButton();
                }
            };
            AutomationProperties.SetName(_providers, SetupText.Provider);
            _key = new PasswordBox { PlaceholderText = SetupText.PasteKey, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(_key, SettingsText.KeyField);
            _ollama = new TextBox { PlaceholderText = Provider.Ollama.DefaultModel(), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(_ollama, SetupText.Model);
            foreach (Control field in new Control[] { _key, _ollama })
            {
                field.KeyDown += (_, e) =>
                {
                    if (e.Key == VirtualKey.Enter)
                    {
                        e.Handled = true;
                        ContinueFromModel();
                    }
                };
            }

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(_key, 1);
            Grid.SetColumn(_ollama, 1);
            row.Children.Add(_providers);
            row.Children.Add(_key);
            row.Children.Add(_ollama);
            _remoteStatus = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            _remote = new StackPanel { Spacing = 7 };
            _remote.Children.Add(row);
            _remote.Children.Add(_remoteStatus);
        }

        // Kept from a screen built before: it leaves its old place first (its Parent does not tell it, out of the tree).
        _remoteHolder?.Children.Remove(_remote);
        _remoteHolder = null;
        _providers!.SelectedIndex = IndexOf(Providers.All, _provider);
        return _remote;
    }

    private void RefreshRemote()
    {
        if (_remoteStatus is null || _key is null || _ollama is null)
        {
            return;
        }

        bool local = _provider.IsLocal();
        _key.Visibility = local ? Visibility.Collapsed : Visibility.Visible;
        _ollama.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        _key.PlaceholderText = _state.SavedKeys.Contains(_provider) ? SettingsText.KeySaved : SetupText.PasteKey;
        (string text, Color color) = _checking ? (SetupText.CheckingKey, _palette.Secondary)
            : _remoteError is { } error ? (error, _palette.Warn)
            : _state.Remote is { } remote ? (SetupText.Using($"{remote.Name()}, {_state.RemoteModel ?? remote.DefaultModel()}"), _palette.Ok)
            : local ? (SetupText.OllamaHere, _palette.Secondary)
            : (SetupText.KeyStays, _palette.Secondary);
        _remoteStatus.Text = text;
        _remoteStatus.Foreground = Brush(color);
    }

    /// <summary>« Télécharger » is the consent: the name, the source and the size are written just above.</summary>
    private void RefreshModelButton()
    {
        if (_primary is not { } button || _state.Step != SetupStep.Model)
        {
            return;
        }

        bool enabled;
        if (_pick == Remote)
        {
            button.Content = _checking ? SetupText.Checking : SetupText.Continue;
            enabled = !_checking;
        }
        else if (LocalModel.FromId(_pick) is { } model)
        {
            bool here = _state.Ready.Contains(model.Id) || _state.Local == model.Id;
            button.Content = here ? SetupText.Continue : SetupText.Download;
            enabled = here || Roomy(model);
        }
        else
        {
            button.Content = SetupText.Continue;
            enabled = false;
        }

        button.IsEnabled = enabled;
        button.Opacity = enabled ? 1 : 0.4;
    }

    private async void ContinueFromModel()
    {
        if (_actions is not { } actions || _state.Step != SetupStep.Model)
        {
            return;
        }

        if (_pick == Remote)
        {
            await Connect(actions);
        }
        else if (LocalModel.FromId(_pick) is { } model && (Roomy(model) || _state.Ready.Contains(model.Id) || _state.Local == model.Id))
        {
            if (_state.Local != model.Id)
            {
                actions.UseLocal(model.Id);
            }

            actions.Go(SetupStep.Language);
        }
    }

    /// <summary>Checks the key with a very small request, then uses the external model.</summary>
    private async Task Connect(ISetupActions actions)
    {
        if (_checking)
        {
            return;
        }

        _checking = true;
        _remoteError = null;
        RefreshRemote();
        RefreshModelButton();
        bool local = _provider.IsLocal();
        string? error;
        try
        {
            error = await actions.UseRemote(_provider, local ? (_ollama?.Text.Trim() ?? "") : "", local ? "" : (_key?.Password ?? ""));
        }
        finally
        {
            _checking = false;
        }

        _remoteError = error;
        if (error is null && _key is not null)
        {
            _key.Password = ""; // kept in the Credential Manager now
        }

        RefreshRemote();
        RefreshModelButton();
        if (error is null)
        {
            actions.Go(SetupStep.Language);
        }
    }

    /// <summary>The free room a model needs, as ModelDownload.SpaceNeeded: what is left to download, and 500 MB more.</summary>
    private long SpaceNeeded(LocalModel model) => _state.Ready.Contains(model.Id)
        ? 0
        : (long)(model.Size * (1 - (_state.Started.TryGetValue(model.Id, out double part) ? part : 0))) + 500_000_000;

    /// <summary>There is room enough for the model (or the room is not known).</summary>
    private bool Roomy(LocalModel model) => _state.FreeSpace <= 0 || _state.FreeSpace >= SpaceNeeded(model);

    // The language: two choices, then a preview that shows what the choice changes, then the download of the model.

    private StackPanel LanguagePage()
    {
        _fixedLanguage ??= _state.Language != ExplanationLanguage.TextSetting ? _state.Language : SystemLanguage();
        var screen = new StackPanel();
        screen.Children.Add(Title(SetupText.LanguageTitle));
        screen.Children.Add(Subtitle(SetupText.LanguageNote));
        var page = new StackPanel { Spacing = 12, Margin = new Thickness(0, 14, 0, 0) };

        _languages = new ComboBox { FontSize = 13, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        foreach (string code in ExplanationLanguage.Choices)
        {
            _languages.Items.Add(SettingsText.NativeName(code));
        }

        AutomationProperties.SetName(_languages, SetupText.LanguageChoice);
        _languages.SelectionChanged += (_, _) =>
        {
            if (!_choosing && _languages is { SelectedIndex: >= 0 } languages)
            {
                _fixedLanguage = ExplanationLanguage.Choices[languages.SelectedIndex];
                _actions?.SetLanguage(_fixedLanguage);
            }
        };
        var always = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, -6, 0, -2) };
        always.Children.Add(ChoiceTitle(SetupText.Always));
        always.Children.Add(_languages);
        _followsText = Choice(ChoiceTitle(SetupText.FollowsText), SetupText.FollowsTextNote);
        _always = Choice(always, SetupText.AlwaysNote);
        _followsText.Checked += (_, _) =>
        {
            if (!_choosing)
            {
                _actions?.SetLanguage(ExplanationLanguage.TextSetting);
            }
        };
        _always.Checked += (_, _) =>
        {
            if (!_choosing && _fixedLanguage is { } language)
            {
                _actions?.SetLanguage(language);
            }
        };
        var choices = new StackPanel();
        choices.Children.Add(_followsText);
        choices.Children.Add(new Rectangle { Height = 1, Fill = Brush(_palette.Line) });
        choices.Children.Add(_always);
        page.Children.Add(Glass(choices));

        _preview = new StackPanel();
        page.Children.Add(_preview);
        _download = new Grid();
        page.Children.Add(_download);
        screen.Children.Add(page);
        RefreshLanguage();
        return screen;
    }

    private TextBlock ChoiceTitle(string text) => new()
    {
        Text = text,
        FontSize = 13.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = Brush(_palette.Ink),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>One of the two choices of the language: its round, its title, and the sentence that says what it does.</summary>
    private RadioButton Choice(UIElement title, string caption)
    {
        var text = new StackPanel { Spacing = 3 };
        text.Children.Add(title);
        text.Children.Add(new TextBlock { Text = caption, FontSize = 12, Foreground = Brush(_palette.Secondary), TextWrapping = TextWrapping.Wrap });
        return new RadioButton
        {
            Content = text,
            GroupName = _languageGroup,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(14, 8, 14, 9),
        };
    }

    private void RefreshLanguage()
    {
        if (_followsText is null || _always is null || _languages is null)
        {
            return;
        }

        _choosing = true;
        try
        {
            bool follows = _state.Language == ExplanationLanguage.TextSetting;
            if (!follows)
            {
                _fixedLanguage = _state.Language;
            }

            _followsText.IsChecked = follows;
            _always.IsChecked = !follows;
            _languages.SelectedIndex = _fixedLanguage is null ? -1 : IndexOf(ExplanationLanguage.Choices, _fixedLanguage);
        }
        finally
        {
            _choosing = false;
        }

        RefreshPreview();
        RefreshDownload();
    }

    /// <summary>
    /// A sentence read, its word lit, and under it the real card, in the language Hoova will explain in. The sentence is in
    /// the other language than the app's, as in the first choice (« A page in French? »); with « Always in » that
    /// language, it is the other one.
    /// </summary>
    private void RefreshPreview()
    {
        if (_preview is null)
        {
            return;
        }

        var other = CardText.French ? EnglishSample : FrenchSample;
        var sample = _state.Language == other.Code ? (other.Code == "en" ? FrenchSample : EnglishSample) : other;
        string target = _state.Language == ExplanationLanguage.TextSetting ? sample.Code : _state.Language;
        string answer = sample.Code == "fr" && target == "en"
            ? FrenchInEnglish
            : Answers.TryGetValue(target, out string? text) ? text : Answers["en"];
        if (answer == _answer)
        {
            return;
        }

        _answer = answer;
        if (_sentence is null || _card is null)
        {
            _sentence = new TextBlock { FontFamily = new FontFamily("Sitka Text"), FontSize = 15, Foreground = Brush(Night), TextWrapping = TextWrapping.Wrap };
            _sentence.LayoutUpdated += (_, _) =>
            {
                if (_placeCard)
                {
                    _placeCard = false;
                    PlaceCard();
                }
            };
            _preview.Children.Add(new Border
            {
                Child = _sentence,
                Background = Brush(Cream),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 11, 16, 11),
            });
            _card = new CardView { HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
            AutomationProperties.SetAccessibilityView(_card, AccessibilityView.Raw);
            _preview.Children.Add(_card);
            _card.Open(new CardContent(CardPhase.Done) { Term = sample.Term, Text = answer, Source = ExplanationSource.Model });
        }
        else
        {
            _card.Update(new CardContent(CardPhase.Done) { Term = sample.Term, Text = answer, Source = ExplanationSource.Model });
        }

        // The word read lights up, as at the double Ctrl.
        _sentence.Inlines.Clear();
        _sentence.TextHighlighters.Clear();
        _term = new Run { Text = sample.Term };
        _sentence.Inlines.Add(new Run { Text = sample.Before });
        _sentence.Inlines.Add(_term);
        _sentence.Inlines.Add(new Run { Text = sample.After });
        var light = new TextHighlighter { Background = Brush(Alpha(Iris, 0.45)) };
        light.Ranges.Add(new TextRange { StartIndex = sample.Before.Length, Length = sample.Term.Length });
        _sentence.TextHighlighters.Add(light);
        _placeCard = true;
    }

    /// <summary>The card opens under the word, as in the app: 32 below the sentence, a little to the left of the word.</summary>
    private void PlaceCard()
    {
        if (_sentence is null || _term is null || _card is null || _preview is null || _preview.ActualWidth <= 0)
        {
            return;
        }

        Rect term = _term.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        double x = _sentence.TransformToVisual(_preview).TransformPoint(new Point(term.X, 0)).X;
        double left = Math.Clamp(x - 10, 0, Math.Max(0, _preview.ActualWidth - _card.CardBounds.Width));
        _card.Margin = new Thickness(left - _card.Room.Left, 32 - _card.Room.Top, 0, 0);
    }

    /// <summary>The download of Hoova's model: its moon that fills, the bytes received and the time left.</summary>
    private void RefreshDownload()
    {
        if (_download is null)
        {
            return;
        }

        LocalModel? model = _state.Remote is null ? LocalModel.FromId(_state.Local) : null;
        string shown = model is null ? ""
            : _state.Failure is { } failure ? "!" + failure
            : _state.ModelReady ? "ready"
            : _state.Preparing is null ? "waking"
            : "filling";
        if (shown != _downloadShown)
        {
            _downloadShown = shown;
            _download.Children.Clear();
            _downloadMoon = null;
            _downloadTitle = _downloadDetail = null;
            if (model is null)
            {
                return;
            }

            if (_state.Failure is { } reason)
            {
                _download.Children.Add(Warning(reason, SetupText.Resume, () => _actions?.Retry()));
                return;
            }

            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _downloadMoon = new MoonProgressView(_state.ModelReady ? _palette.Ok : _palette.Moon)
            {
                Width = 20,
                Height = 20,
                VerticalAlignment = VerticalAlignment.Center,
            };
            row.Children.Add(_downloadMoon);
            var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            _downloadTitle = new TextBlock
            {
                FontSize = _state.ModelReady ? 12.5 : 13,
                Foreground = Brush(_state.ModelReady ? _palette.Ok : _palette.Ink),
                TextWrapping = TextWrapping.Wrap,
            };
            words.Children.Add(_downloadTitle);
            if (!_state.ModelReady)
            {
                _downloadDetail = new TextBlock { FontSize = 11.5, Foreground = Brush(_palette.Ink), TextWrapping = TextWrapping.Wrap };
                words.Children.Add(_downloadDetail);
            }

            Grid.SetColumn(words, 1);
            row.Children.Add(words);
            Border card = Glass(row);
            card.Padding = new Thickness(14, 10, 14, 10);
            _download.Children.Add(card);
        }

        if (model is null || _downloadMoon is null || _downloadTitle is null)
        {
            return;
        }

        if (_state.ModelReady)
        {
            _downloadMoon.Value = 1;
            _downloadTitle.Text = SetupText.Ready(model);
        }
        else if (_state.Preparing is not double value)
        {
            _downloadMoon.Value = _state.Started.TryGetValue(model.Id, out double started) ? started : 0;
            _downloadTitle.Text = SetupText.Waking;
            _downloadDetail?.SetValue(TextBlock.TextProperty, SetupText.FewSeconds);
        }
        else
        {
            _downloadMoon.Value = value;
            _downloadTitle.Text = SetupText.Filling(value);
            string detail = SetupText.Progress(model, (long)(model.Size * Math.Clamp(value, 0, 1)));
            _downloadDetail?.SetValue(TextBlock.TextProperty, Remaining() is { } left ? $"{detail}, {left}" : detail);
        }
    }

    /// <summary>The progress of the download over time, to tell the time left.</summary>
    private void Record(double? value)
    {
        if (value is not double part)
        {
            _samples.Clear();
            return;
        }

        long now = Stopwatch.GetTimestamp();
        _samples.Add((now, part));
        _samples.RemoveAll(sample => Stopwatch.GetElapsedTime(sample.Time, now) > TimeSpan.FromSeconds(20));
    }

    /// <summary>The time left, from the speed of the last 20 seconds.</summary>
    private string? Remaining()
    {
        if (_samples.Count < 2)
        {
            return null;
        }

        (long firstTime, double first) = _samples[0];
        (long lastTime, double last) = _samples[^1];
        double elapsed = Stopwatch.GetElapsedTime(firstTime, lastTime).TotalSeconds;
        if (elapsed <= 3 || last <= first)
        {
            return null;
        }

        double seconds = (1 - last) / ((last - first) / elapsed);
        if (seconds >= 2 * 3600)
        {
            return null;
        }

        return seconds < 60 ? SetupText.LessThanAMinute : SetupText.MinutesLeft((int)Math.Ceiling(seconds / 60));
    }

    /// <summary>The language of Windows, if Hoova speaks it; English otherwise.</summary>
    private static string SystemLanguage()
    {
        string code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        code = code == "zh" ? "zh-Hans" : code;
        return ExplanationLanguage.Choices.Contains(code) ? code : "en";
    }

    // The trial: a page of a book, the same word twice with two meanings, Hoova sitting at its corner.

    private StackPanel TrialPage()
    {
        var screen = new StackPanel();
        screen.Children.Add(_trialTitle = Title(""));
        screen.Children.Add(_trialSubtitle = Subtitle(""));

        _book = new RichTextBlock
        {
            FontFamily = new FontFamily("Sitka Text"),
            FontSize = 17,
            Foreground = Brush(Night),
            IsTextSelectionEnabled = true,
            SelectionHighlightColor = Brush(Alpha(Iris, 0.6)),
            TextWrapping = TextWrapping.Wrap,
        };
        string[] sentences = [SetupText.FirstSentence, SetupText.SecondSentence];
        for (int i = 0; i < sentences.Length; i++)
        {
            var run = new Run { Text = sentences[i] };
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, i < sentences.Length - 1 ? 6 : 0) };
            paragraph.Inlines.Add(run);
            _book.Blocks.Add(paragraph);
            _sentences.Add(run);
        }

        _dots = new Canvas { IsHitTestVisible = false };
        _book.SizeChanged += (_, _) => DrawDots();
        var text = new Grid();
        text.Children.Add(_book);
        text.Children.Add(_dots);
        var shape = new CornerRadius(6, 14, 14, 6);
        var paper = new Border { Child = text, Background = Brush(Cream), CornerRadius = shape, Padding = new Thickness(22, 14, 22, 14) };
        var edge = new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Background = Brush(Iris), CornerRadius = new CornerRadius(6, 0, 0, 6) };

        // Until the model is ready, the page waits, with its moon that fills.
        _waitingMoon = new MoonProgressView(Purple) { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        _waitingText = new TextBlock
        {
            FontSize = 12.5,
            Foreground = Brush(Alpha(Night, 0.75)),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 420,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var waiting = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 16, 0),
        };
        waiting.Children.Add(_waitingMoon);
        waiting.Children.Add(_waitingText);
        _waiting = new Border { Child = waiting, Background = Brush(Alpha(Cream, 0.92)), CornerRadius = shape };

        // Sitting at the corner of the page, it reads; it goes into the card, then comes back to sit there.
        _sitter = new SittingMascotView(42, MascotMood.Happy)
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -42 * SittingMascotView.Seat, 22, 0),
        };
        var hop = new TranslateTransform();
        _sitter.RenderTransform = hop;
        Live(_sitter.Mascot, new Point(-9, 8));
        SetHoova(_sitter.Mascot, hop);

        var book = new Grid { Margin = new Thickness(0, 14 + 34, 0, 0) };
        book.Children.Add(paper);
        book.Children.Add(edge);
        book.Children.Add(_waiting);
        book.Children.Add(_sitter);
        screen.Children.Add(book);
        screen.Children.Add(_hint = Hint("", 10));

        // « Ouvrir Hoova au démarrage du PC »: checked ahead, it counts only on « Terminer ». Off in Windows, or by a
        // policy, only Windows changes it.
        bool available = _state.Startup is StartupState.On or StartupState.Off;
        var startup = new CheckBox
        {
            Content = SetupText.OpenAtLogin,
            IsChecked = available && _launchAtLogin,
            IsEnabled = available,
            FontSize = 12.5,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0),
        };
        startup.Click += (_, _) => _launchAtLogin = startup.IsChecked == true;
        _startup = startup;
        screen.Children.Add(startup);
        if (!available)
        {
            TextBlock note = Note(_state.Startup == StartupState.ByPolicy ? SettingsText.ByPolicy : SettingsText.OffInWindows);
            note.HorizontalAlignment = HorizontalAlignment.Center;
            note.TextAlignment = TextAlignment.Center;
            screen.Children.Add(note);
        }

        RefreshTrial();
        return screen;
    }

    private void RefreshTrial()
    {
        if (_trialTitle is null || _trialSubtitle is null || _hint is null || _waiting is null || _waitingMoon is null || _waitingText is null
            || _sitter is null)
        {
            return;
        }

        bool celebrated = Celebrated;
        string key = SettingsText.Key(_state.TriggerKey);
        _trialTitle.Text = celebrated ? SetupText.FullMoon : SetupText.YourTurn;
        _trialSubtitle.Text = celebrated ? SetupText.AllSet : SetupText.HoverThen(key);
        _hint.Text = celebrated ? SetupText.TryTheOther : SetupText.TwoMeanings;
        _waiting.Visibility = _state.ModelReady ? Visibility.Collapsed : Visibility.Visible;
        _waitingMoon.Value = _state.Preparing ?? 0;
        _waitingText.Text = _state.Failure ?? (_state.Preparing is double part ? SetupText.StillFilling(part) : SetupText.WakingSoon);
        _sitter.Mascot.Mood = celebrated ? MascotMood.Proud : _state.ModelReady ? MascotMood.Reading : MascotMood.Happy;
        _sitter.Mascot.MoonAge = !_state.ModelReady && _state.Preparing is double fill
            ? 0.04 + (0.46 * Math.Clamp(fill, 0, 1))
            : MascotGeometry.MoonAge(DateTimeOffset.Now);
        if (_sitterAway != _cardOpen)
        {
            double time = _sitterAway is null || !_animations ? 0 : 0.22;
            _sitterAway = _cardOpen;
            To(_sitter, "Opacity", _cardOpen ? 0 : 1, time);
        }

        Look();
    }

    /// <summary>« Terminer »: the box of the startup counts, and the welcome is over (Hoova flies to its icon).</summary>
    private void Finish()
    {
        bool available = _state.Startup is StartupState.On or StartupState.Off;
        bool on = _startup?.IsChecked == true;
        if (available && on != (_state.Startup == StartupState.On))
        {
            _actions?.SetStartup(on);
        }

        _actions?.Go(SetupStep.Done);
    }

    /// <summary>The word to hover, underlined with violet dots in each sentence.</summary>
    private void DrawDots()
    {
        if (_dots is null)
        {
            return;
        }

        _dots.Children.Clear();
        SolidColorBrush ink = Brush(Purple);
        string word = SetupText.TrialWord;
        foreach (Run run in _sentences)
        {
            int at = run.Text.IndexOf(word, StringComparison.Ordinal);
            if (at < 0 || Span(run, at, at + word.Length) is not { } span)
            {
                continue;
            }

            for (double x = span.X + 1; x <= span.X + span.Width - 1; x += 3.2)
            {
                var dot = new Ellipse { Width = 1.8, Height = 1.8, Fill = ink };
                Canvas.SetLeft(dot, x - 0.9);
                Canvas.SetTop(dot, span.Y + span.Height - 3);
                _dots.Children.Add(dot);
            }
        }
    }

    private Capture? CaptureInBook(Point point)
    {
        if (ScreenOf(_state.Step) != SetupStep.Trial || !_state.ModelReady || _book is not { XamlRoot: not null } book)
        {
            return null;
        }

        Point local = TransformToVisual(book).TransformPoint(point);
        if (local.X < 0 || local.Y < 0 || local.X > book.ActualWidth || local.Y > book.ActualHeight)
        {
            return null;
        }

        TextPointer at = book.GetPositionFromPoint(local);

        // The selection, when the pointer is on it.
        string selected = book.SelectedText.Trim();
        if (selected.Length > 0 && book.SelectionStart is { } start && book.SelectionEnd is { } end
            && at.Offset >= start.Offset && at.Offset <= end.Offset)
        {
            var context = new List<string>();
            Rect? anchor = null;
            foreach (Run run in _sentences)
            {
                int first = run.ContentStart.Offset;
                int from = Math.Max(start.Offset, first) - first;
                int to = Math.Min(end.Offset, run.ContentEnd.Offset) - first;
                if (to > from)
                {
                    context.Add(run.Text);
                    anchor ??= Span(run, from, to);
                }
            }

            if (context.Count > 0)
            {
                return Captured(selected, string.Join(" ", context), anchor);
            }
        }

        foreach (Run run in _sentences)
        {
            int first = run.ContentStart.Offset;
            if (at.Offset < first || at.Offset > run.ContentEnd.Offset)
            {
                continue;
            }

            (int from, int to) = Word(run.Text, at.Offset - first);
            if (to <= from || Span(run, from, to) is not { } span)
            {
                return null;
            }

            // Only on the word itself, not beside it nor between two lines.
            var around = new Rect(span.X - 2, span.Y - 2, span.Width + 4, span.Height + 4);
            return around.Contains(local) ? Captured(run.Text[from..to], run.Text, span) : null;
        }

        return null;
    }

    private Capture Captured(string term, string context, Rect? span)
    {
        CaptureAnchor? anchor = null;
        if (span is { } rect && _book is not null)
        {
            Rect place = _book.TransformToVisual(this).TransformBounds(rect);
            anchor = new CaptureAnchor(place.X, place.Y, place.Width, place.Height);
        }

        return new Capture(term, context) { Method = CaptureMethod.Setup, Anchor = anchor };
    }

    /// <summary>The word around a place in a sentence: letters, digits, hyphens and apostrophes.</summary>
    private static (int From, int To) Word(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        if (index >= text.Length || !IsWordCharacter(text[index]))
        {
            if (index == 0 || !IsWordCharacter(text[index - 1]))
            {
                return (index, index);
            }

            index--;
        }

        int from = index;
        int to = index;
        while (from > 0 && IsWordCharacter(text[from - 1]))
        {
            from--;
        }

        while (to < text.Length && IsWordCharacter(text[to]))
        {
            to++;
        }

        return (from, to);
    }

    private static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character) || character == '-' || character == (char)0x27 || character == (char)0x2019;

    /// <summary>The rectangle of characters [from, to) of a sentence of the book, in the book's coordinates; null before its layout.</summary>
    private static Rect? Span(Run run, int from, int to)
    {
        TextPointer? start = run.ContentStart.GetPositionAtOffset(from, LogicalDirection.Forward);
        TextPointer? end = run.ContentStart.GetPositionAtOffset(to, LogicalDirection.Backward);
        if (start is null || end is null)
        {
            return null;
        }

        Rect first = start.GetCharacterRect(LogicalDirection.Forward);
        Rect last = end.GetCharacterRect(LogicalDirection.Backward);
        if (first.Height <= 0)
        {
            return null;
        }

        // On one line, up to the end of the last character; across two lines, the first one only.
        double right = Math.Abs(last.Y - first.Y) < first.Height / 2 ? last.X + last.Width : first.X + first.Width;
        return new Rect(first.X, first.Y, Math.Max(right - first.X, 1), first.Height);
    }

    /// <summary>The same colors in every state of a toggle button of Windows: the view decides them, by its brushes.</summary>
    private static void Paint(FrameworkElement control, string prefix, Brush fill, Brush hover, Brush ink, Brush edge)
    {
        foreach (string state in new[] { "", "Checked" })
        {
            control.Resources[prefix + "Background" + state] = fill;
            control.Resources[prefix + "Background" + state + "PointerOver"] = hover;
            control.Resources[prefix + "Background" + state + "Pressed"] = hover;
            foreach (string pointer in new[] { "", "PointerOver", "Pressed" })
            {
                control.Resources[prefix + "Foreground" + state + pointer] = ink;
                control.Resources[prefix + "BorderBrush" + state + pointer] = edge;
            }
        }
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A key in the sky of the first screen: its face, its letters, its mint light.</summary>
    private sealed record Keycap(Border Face, TextBlock Label, Rectangle Halo);

    /// <summary>A card of the model screen, and the Hoova that stands on it when it is picked.</summary>
    private sealed record ModelCard(
        string Id, ToggleButton Button, SolidColorBrush Fill, SolidColorBrush Edge, StackPanel Facts, MascotView Hoova,
        TranslateTransform Drop, TranslateTransform Hop)
    {
        public bool? Standing { get; set; }
    }
}
