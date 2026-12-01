using System.Diagnostics;
using Hoova.Card;
using Hoova.Core;
using Hoova.Gesture;
using Hoova.Reading;
using Hoova.Settings;
using Hoova.Tray;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.Win32;
using DrawingPoint = System.Drawing.Point;

namespace Hoova;

/// <summary>
/// The application, with no main window: an icon in the notification area, a watcher of the double Ctrl,
/// a reader of the text under the pointer, the brain that explains it, and a card that opens at the pointer
/// without ever taking the keyboard.
/// </summary>
public partial class App : Application
{
    /// <summary>Hoova's icon, drawn by the interface session, for the title bars of its windows.</summary>
    internal static string IconPath { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon", "AppIcon.ico");

    private readonly DoubleTapDetector _gesture = new(RawInputWatcher.IsKeyDown);
    private readonly SelectionGestures _selection = new();
    private DispatcherQueue? _interface;

    /// <summary>
    /// The two cards, created at launch, hidden: a word of one can be explained in the other (Hoova on Hoova), never more
    /// than two at once, as on the Mac.
    /// </summary>
    private readonly CardWindow?[] _cards = new CardWindow?[2];

    /// <summary>The card opened last, in front of the other: a double Ctrl on both looks at it first.</summary>
    private int _newest;
    private readonly Streak _streak = new();
    private GlowWindow? _glow;
    private TrayIcon? _tray;
    private RawInputWatcher? _input;
    private Reader? _reader;
    private IEngine _engine = new NoEngine();
    private bool _modelLoaded;
    private TrayMenuWindow? _menu;
    private About.AboutWindow? _about;
    private ModelStatus _modelStatus = ModelStatus.Loading;
    private string? _modelFailure;
    private int _lookX;
    private int _lookY;
    private int _lookPending;

    /// <summary>The explanation under way: a new gesture stops it. Interface thread.</summary>
    private CancellationTokenSource? _explaining;

    public App()
    {
#if DEBUG
        WriteDevelopmentLog();
#endif
        InitializeComponent();

        // Hoova lives in the notification area: only "Quit" ends it, never a closed window.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
    }

#if DEBUG
    /// <summary>
    /// Development builds only: the log is also written to HoovaDev\logs\hoova-debug.log, each line with its time, for the
    /// engine session's measures. It holds times, sizes and ways of reading, never the text read.
    /// </summary>
    private static void WriteDevelopmentLog()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "HoovaDev", "logs");
            Directory.CreateDirectory(folder);
            Trace.Listeners.Add(new TimedListener(Path.Combine(folder, "hoova-debug.log")));
            Trace.AutoFlush = true;
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Development log: {e.GetType().Name}");
        }
    }

    private sealed class TimedListener(string path) : TextWriterTraceListener(path)
    {
        public override void WriteLine(string? message) => base.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {message}");
    }
#endif

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _interface = DispatcherQueue.GetForCurrentThread();
        Views.CardText.French = AppText.WindowsSpeaksFrench(); // the language of every text, before any window
        _cards[0] = new CardWindow(); // created once, at launch, hidden
        _cards[1] = new CardWindow();
        _glow = new GlowWindow();
        _tray = new TrayIcon("Hoova", OpenMenu);
        _reader = new Reader();
        _languageSetting = Preferences.Language;
        _language = new ExplanationLanguage(new SimpleLanguageRecognizer(), setting: () => Volatile.Read(ref _languageSetting));
        _gesture.Trigger = Preferences.TriggerKey;
        Debug.WriteLine($"Gesture: {Preferences.TriggerKey}{(Preferences.Shortcut is null ? "" : ", and a classic shortcut")}");
        GestureChanged();
        UseEngine(StartingEngine());
        _gesture.FirstTap += OnFirstTap;
        _gesture.DoubleTap += OnDoubleTap;
        _selection.SelectionMade += OnSelectionMade;

        _input = new RawInputWatcher();
        _input.Key += OnKey;
        _input.LeftButton += OnLeftButton;
        _input.Click += OnClick;
        _input.Wheel += OnWheel;
        _input.MouseMove += OnMouseMove;
        _input.Shortcut += OnDoubleTap; // the classic shortcut does what the double tap does
#if DEBUG
        _input.TestGesture += OnDoubleTap; // the engine session's tests: keys sent by a program do not count
        _input.TestFirstTap += OnFirstTap;
#endif
        _input.Start();
        if (Preferences.Shortcut is { } shortcut)
        {
            Volatile.Write(ref _shortcutKey, shortcut.Key);
            if (!_input.SetShortcut(shortcut))
            {
                Debug.WriteLine("Shortcut: taken by another app since it was chosen.");
            }
        }

        _ = PrepareAsync(); // the model comes into memory at launch, as on the Mac
        if (Preferences.SetupStep != Setup.SetupStep.Done)
        {
            _ = OpenSetupAsync(); // the welcome, at the first launch, or where it was left
        }
    }

    /// <summary>The model left memory, or came into it: the icon sleeps, or wakes up.</summary>
    private void OnLoadedChanged(bool loaded)
    {
        Volatile.Write(ref _modelLoaded, loaded);
        _interface?.TryEnqueue(() =>
        {
            if (_tray is { } tray)
            {
                tray.Asleep = !loaded;
            }
        });
    }

    // The handlers below, up to HideCard, run on the input thread.

    private void OnKey(GestureKey key, bool right, ushort virtualKey, bool down)
    {
        long now = Stopwatch.GetTimestamp();
        _selection.Key(key, virtualKey, down, now);
        if (down)
        {
            _gesture.KeyDown(key, right, now);

            // A key closes the cards, as on the Mac (Popup.swift, keyDown): not a modifier alone, so that a double Ctrl on
            // a card explains its word (Hoova on Hoova); not the key of the classic shortcut, which may arrive after it
            // opened one.
            if (key == GestureKey.Other && virtualKey != Volatile.Read(ref _shortcutKey))
            {
                HideCards();
            }
        }
        else
        {
            _gesture.KeyUp(key, right, now);
        }
    }

    private void OnLeftButton(bool down)
    {
        long now = Stopwatch.GetTimestamp();
        PInvoke.GetCursorPos(out DrawingPoint pointer);
        if (down)
        {
            _selection.LeftButtonDown(pointer, now);
        }
        else
        {
            _selection.LeftButtonUp(pointer, now);
        }
    }

    private void OnClick()
    {
        _gesture.Interrupt();
        if (PInvoke.GetCursorPos(out DrawingPoint pointer) && AnyCardOpen() && CardUnder(pointer) is null)
        {
            HideCards(); // a click outside the cards closes them
        }
    }

    private void OnWheel()
    {
        _gesture.Interrupt();
        HideCards();
    }

    private void OnMouseMove()
    {
        if (!AnyCardOpen() || !PInvoke.GetCursorPos(out DrawingPoint pointer))
        {
            return;
        }

        // The cards close when the pointer goes far from where they opened, unless it goes to one of them.
        bool near = false;
        foreach (CardWindow? card in _cards)
        {
            near |= card is { IsOpen: true } && !card.IsTooFar(pointer);
        }

        if (!near)
        {
            HideCards();
            return;
        }

        // Hoova's eyes follow the pointer: its latest position, with at most one update waiting.
        Volatile.Write(ref _lookX, pointer.X);
        Volatile.Write(ref _lookY, pointer.Y);
        if (Interlocked.Exchange(ref _lookPending, 1) == 0)
        {
            _interface?.TryEnqueue(() =>
            {
                Volatile.Write(ref _lookPending, 0);
                var latest = new DrawingPoint(Volatile.Read(ref _lookX), Volatile.Read(ref _lookY));
                foreach (CardWindow? card in _cards)
                {
                    card?.LookAt(latest);
                }
            });
        }
    }

    private bool AnyCardOpen() => _cards[0] is { IsOpen: true } || _cards[1] is { IsOpen: true };

    /// <summary>The open card under a point, the newest first; null when the point is on neither. Safe from any thread.</summary>
    private CardWindow? CardUnder(DrawingPoint point)
    {
        int newest = Volatile.Read(ref _newest);
        foreach (int index in (ReadOnlySpan<int>)[newest, 1 - newest])
        {
            if (_cards[index] is { IsOpen: true } card && card.Contains(point))
            {
                return card;
            }
        }

        return null;
    }

    /// <summary>
    /// The gesture: the double tap, or the classic shortcut. The screen is captured first, before the card shows, so
    /// that the card never hides the text read on the screen. Then the card opens at once, and the explanation follows.
    /// </summary>
    private void OnDoubleTap()
    {
        PInvoke.GetCursorPos(out DrawingPoint pointer);
        bool selectionLikely = _selection.SelectionIsLikely;
        Task<ReadResult>? early = TakeEarlyReading(pointer, selectionLikely);

        // In Hoova's own windows, the gesture is the welcome's, or nothing (the settings, whose shortcut recorder must
        // hear Ctrl; the menu), as on the Mac.
        PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), out uint process);
        if (process == (uint)Environment.ProcessId)
        {
            _interface?.TryEnqueue(() => SetupGesture(pointer));
            return;
        }

        // On a card, the gesture explains one of its words in the other card (Hoova on Hoova): the card gives its own
        // text, nothing is read on the screen.
        if (CardUnder(pointer) is { } source)
        {
            _interface?.TryEnqueue(() =>
            {
                if (source.CaptureAt(pointer) is { } capture)
                {
                    _ = ExplainAsync(pointer, selectionLikely: false, screen: null, given: capture, source: source);
                }
            });
            return;
        }

        // The selection read when it was made serves if it was made in the app in front. A gesture on another text than
        // the one prepared stops the preparation: it would only delay this explanation.
        Capture? remembered = selectionLikely ? RememberedIn(process) : null;
        if (early is null && remembered is null)
        {
            StopPreparation();
        }

        // The reading of the first Ctrl has its own capture of the screen, taken then.
        ScreenShot? screen = early is null ? ScreenShot.TryTake(pointer) : null;
        _interface?.TryEnqueue(() => _ = ExplainAsync(pointer, selectionLikely, screen, early: early, remembered: remembered));
    }

    private void HideCards()
    {
        foreach (CardWindow? card in _cards)
        {
            if (card is not null && card.BeginHide())
            {
                _interface?.TryEnqueue(() =>
                {
                    card.Hide();
                    if (_setup is { } setup)
                    {
                        setup.CardOpen = false; // Hoova comes back on the welcome's page
                    }
                });
            }
        }
    }

    /// <summary>
    /// The explanation, as in AppDelegate.swift on the Mac. The card opens at once, reading; then it shows the term and
    /// the explanation as it is written, or « Je me réveille… » while the model comes into memory. A new gesture stops
    /// the explanation under way; a closed card lets it finish, so that it is remembered. Interface thread.
    /// </summary>
    /// <param name="given">A text given as it is, without reading: the welcome's sample sentence, or a card's word.</param>
    /// <param name="source">The card the word comes from (Hoova on Hoova): the new card opens in the other one, under it.</param>
    /// <param name="early">The reading started at the first Ctrl, under the same point.</param>
    /// <param name="remembered">The selection read when it was made, in the app in front.</param>
    private async Task ExplainAsync(
        DrawingPoint pointer, bool selectionLikely, ScreenShot? screen, Capture? given = null, CardWindow? source = null,
        Task<ReadResult>? early = null, Capture? remembered = null)
    {
        if (_cards[0] is not { } first || _cards[1] is not { } second || _reader is null || _input is null)
        {
            return;
        }

        _explaining?.Cancel();
        _explaining?.Dispose();
        var explaining = new CancellationTokenSource();
        _explaining = explaining;
        CancellationToken token = explaining.Token;

        // Hoova on Hoova: the other card, under the word; the one that no longer serves goes. Otherwise the first card,
        // and any card open before goes.
        CardWindow card = source is null ? first : ReferenceEquals(source, first) ? second : first;
        foreach (CardWindow other in (ReadOnlySpan<CardWindow>)[first, second])
        {
            if (!ReferenceEquals(other, source) && other.BeginHide())
            {
                other.Hide();
            }
        }

        void Display(CardContent content)
        {
            if (!token.IsCancellationRequested)
            {
                card.Update(content);
                _streak.Follow(content);
                Working(content);
            }
        }

        long start = Stopwatch.GetTimestamp();
        var reading0 = new CardContent(CardPhase.Reading);
        (int level, bool awakening) = _streak.Join(reading0);
        bool flying = source is not null && level >= 3 && source.Level >= 3 && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        card.Show(reading0, new CardLook(level, awakening, Nested: source is not null, Flying: flying), under: source is null ? null : given?.Anchor);
        Volatile.Write(ref _newest, ReferenceEquals(card, first) ? 0 : 1);
        Working(reading0);
        if (source is not null)
        {
            // Hoova leaves the card the word comes from: it slips behind it, or flies to the new one.
            source.SendMascotAway(flying);
            if (flying)
            {
                _interface?.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    if (source.MascotOnScreen() is { } from && card.MascotOnScreen() is { } to)
                    {
                        (_flight ??= new Setup.FlightWindow()).FlyBetween(from, to);
                    }
                });
            }
        }
        else if (given is not null && _setup is { } setup)
        {
            setup.CardOpen = true; // one Hoova on the screen: it leaves the welcome's page while the card is there
        }

        // The word lights up once known (Glow.swift): at once when it was given, at the end of the reading otherwise.
        if (given?.Anchor is { } givenWord)
        {
            _glow?.Show(givenWord);
        }

        Task<ReadResult> reading = given is not null
            ? Task.FromResult(new ReadResult(given, false, TimeSpan.Zero))
            : early ?? _reader.ReadAsync(pointer, selectionLikely, screen, _input.Window, remembered);

        // A slow reading is a reading on the screen: the first one makes Windows prepare its text recognition (the
        // Mac's « J'apprends à lire ton écran… », 13 November).
        if (await Task.WhenAny(reading, Task.Delay(TimeSpan.FromSeconds(1))) != reading)
        {
            Display(new CardContent(CardPhase.Reading) { LearningToRead = true });
        }

        ReadResult read = await reading;
        if (token.IsCancellationRequested)
        {
            return;
        }

        if (read.Capture is not { } capture)
        {
            Debug.WriteLine($"Nothing read in {read.Elapsed.TotalMilliseconds:F0} ms{(read.Unreadable ? ", one color only" : "")}");
            Display(new CardContent(read.Unreadable ? CardPhase.Blank : CardPhase.NothingFound));
            return;
        }

        if (given is null && capture.Anchor is { } word)
        {
            _glow?.Show(word);
        }

        // The model is not in memory at the first launch, nor after a pause: Hoova wakes up.
        var content = new CardContent(Volatile.Read(ref _modelLoaded) ? CardPhase.Writing : CardPhase.WaitingModel)
        {
            Term = capture.Term,
            Title = capture.Title,
        };
        Display(content);
        TimeSpan? firstWord = null;
        try
        {
            await foreach (Explanation explanation in _engine.ExplainAsync(capture, token))
            {
                if (firstWord is null && explanation.Text.Length > 0)
                {
                    firstWord = Stopwatch.GetElapsedTime(start);
                }

                content = content with
                {
                    Phase = explanation.IsFinal ? CardPhase.Done
                        : explanation.Text.Length > 0 ? CardPhase.Writing : content.Phase,
                    Text = explanation.Text,
                    Uncertain = explanation.Uncertain,
                    Source = explanation.IsFinal ? explanation.Source : null,
                };
                Display(content);
                if (explanation.IsFinal)
                {
                    ModelIs(ModelStatus.Ready);
                    if (capture.Method == CaptureMethod.Setup && explanation.Text.Length > 0)
                    {
                        TrialExplained();
                    }

                    Debug.WriteLine(
                        $"Explained ({capture.Method}{(early is not null ? ", read from the first Ctrl" : "")}"
                        + $"{(capture.ContextFromSelection ? ", context read at the selection" : "")}): read in "
                        + $"{read.Elapsed.TotalMilliseconds:F0} ms, first word after "
                        + $"{firstWord?.TotalMilliseconds ?? 0:F0} ms, all after {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms"
                        + $"{(explanation.FromMemory ? ", from memory" : "")}{(explanation.WasPrepared ? ", prepared" : "")}");
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A new gesture took over.
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Explanation failed: {(e as EngineException)?.Error.ToString() ?? e.GetType().Name}");
            ModelFailed(e);
            Display(new CardContent(CardPhase.Failed) { Failure = Sentence(e) });
        }
    }

    /// <summary>The icon reads while Hoova reads and writes, even with its card closed (onWorkChange on the Mac).</summary>
    private void Working(CardContent content)
    {
        if (_tray is { } tray)
        {
            tray.Working = content.Phase is CardPhase.Reading or CardPhase.WaitingModel or CardPhase.Writing;
        }
    }

    /// <summary>Brings the model into memory. A failure is told by the menu, and by the next explanation.</summary>
    private async Task PrepareAsync()
    {
        bool loading = !Volatile.Read(ref _modelLoaded);
        if (loading)
        {
            ModelIs(ModelStatus.Loading);
        }

        long start = Stopwatch.GetTimestamp();
        try
        {
            await _engine.PrepareAsync();
            if (loading && Volatile.Read(ref _modelLoaded))
            {
                Debug.WriteLine($"Model in memory after {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms");
            }

            ModelIs(ModelStatus.Ready);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Preparing the model: {(e as EngineException)?.Error.ToString() ?? e.GetType().Name}");
            ModelFailed(e);
        }
    }

    /// <summary>Where the model is, for its line in the menu. Interface thread.</summary>
    private void ModelIs(ModelStatus status, string? failure = null)
    {
        bool changed = status != _modelStatus || failure != _modelFailure;
        _modelStatus = status;
        _modelFailure = failure;
        if (changed)
        {
            RefreshWindows(); // the welcome waits for the model to be ready
        }
    }

    /// <summary>A missing model is to be chosen; any other failure makes it unavailable, with its reason.</summary>
    private void ModelFailed(Exception e)
    {
        if (e is EngineException { Error: EngineError.NoModel or EngineError.ModelMissing })
        {
            ModelIs(ModelStatus.Missing);
        }
        else if (e is EngineException { Error: EngineError.ServerMissing or EngineError.ServerFailed or EngineError.RequestFailed })
        {
            ModelIs(ModelStatus.Failed, Sentence(e));
        }
    }

    /// <summary>A click on the icon: Hoova's menu, made afresh with where the model is. Interface thread.</summary>
    private void OpenMenu(DrawingPoint anchor, bool keyboard)
    {
        _menu ??= new TrayMenuWindow();
        var state = new TrayMenuState
        {
            Gesture = GestureLabel(),
            SetupPending = Preferences.SetupStep != Setup.SetupStep.Done,

            // No model chosen yet, nor any on this PC: the line says « IA », « À choisir », and opens the welcome.
            ModelName = _engine is NoEngine || (!Preferences.ModelChosen && Engines.ModelPath(Preferences.LocalModel) is null)
                ? null : _engine.ModelName,
            RemoteModel = _engine is RemoteEngine,
            ModelStatus = _modelStatus,
            ModelFailure = _modelFailure,
            CanOpenSettings = true,
            CanOpenAbout = true,
        };
        _menu.Open(state, new MenuActions(this), anchor, keyboard);
    }

    /// <summary>What the lines of the menu do.</summary>
    private sealed class MenuActions(App app) : ITrayMenuActions
    {
        public void FinishSetup() => _ = app.OpenSetupAsync();

        public void About() => (app._about ??= new About.AboutWindow()).Show();

        public void Settings() => _ = app.OpenSettingsAsync();

        /// <summary>The page that opens a new issue on Hoova's GitHub, where its templates are chosen.</summary>
        public void ReportProblem() =>
            _ = Windows.System.Launcher.LaunchUriAsync(new Uri("https://github.com/Teay2026/hoova/issues/new/choose"));

        public void Quit() => app.Quit();
    }

    /// <summary>
    /// Why the explanation failed, in the Mac's sentence, for the card and the menu; null when there is nothing more to
    /// say than « Je n'ai pas réussi ».
    /// </summary>
    private string? Sentence(Exception e)
    {
        if (e is not EngineException failure)
        {
            return null;
        }

        Provider? provider = _engine is RemoteEngine ? Preferences.Provider : null;
        return AppText.Failure(
            failure, provider?.Name(), provider is { } chosen ? Preferences.RemoteModel(chosen) ?? chosen.DefaultModel() : null);
    }

    private void Quit() => _ = QuitAsync();

    private async Task QuitAsync()
    {
        _input?.Dispose();
        _reader?.Dispose();
        _tray?.Dispose();
        _explaining?.Cancel();
        _download?.Cancel(); // the download resumes where it stopped, next time
        try
        {
            // llama-server stops with Hoova in any case, through a Windows job: this lets it stop cleanly first.
            await _engine.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Stopping the model: {e.GetType().Name}");
        }

        Exit();
    }
}
