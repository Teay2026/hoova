using Hoova.Core;
using Hoova.Gesture;
using Hoova.Settings;

namespace Hoova.Setup;

/// <summary>
/// The steps of the welcome window, at the first launch, in order (SetupStep in Setup.swift). Windows asks for no
/// permission: the Mac's step of the two keys is gone, and the welcome has four screens and four moons (the user's
/// choice, 28 November: « A, quatre écrans »).
/// </summary>
internal enum SetupStep
{
    /// <summary>What Hoova does, and the gesture: Hoova sleeps until it is made, then the key can be changed.</summary>
    Welcome,

    /// <summary>The model: Gemma 4 E2B, E4B or an external one, without advice, and its download.</summary>
    Model,

    /// <summary>The language of the explanations, while the model downloads.</summary>
    Language,

    /// <summary>The gesture tried on the sample sentence, with the real card; Hoova at startup.</summary>
    Trial,

    /// <summary>The welcome is over: it no longer opens at launch.</summary>
    Done,
}

/// <summary>
/// What the welcome window shows (SetupState in Setup.swift). The app makes a new one each time something changes: the
/// gesture, a download that moves, the trial. A field more is asked of the engine session.
/// </summary>
internal sealed record SetupState
{
    /// <summary>The step shown. It is kept: after a relaunch, the welcome comes back to the same place.</summary>
    public SetupStep Step { get; init; }

    /// <summary>Hoova woke up on the first screen: the gesture was made there, or « Skip » was chosen.</summary>
    public bool Awake { get; init; }

    public TriggerKey TriggerKey { get; init; }

    /// <summary>
    /// PowerToys runs with Find My Mouse, which also answers a double tap on the left Ctrl: the welcome says so, and
    /// offers the right Ctrl.
    /// </summary>
    public bool PowerToysConflict { get; init; }

    /// <summary>Hoova opens when Windows starts (<see cref="ISetupActions.SetStartup"/>).</summary>
    public StartupState Startup { get; init; }

    /// <summary>The memory of this PC, in bytes: the facts of each model say what they take, without advice.</summary>
    public long Memory { get; init; }

    /// <summary>The free room on the disk of the models, in bytes.</summary>
    public long FreeSpace { get; init; }

    /// <summary>The models of Hoova complete on this PC (<see cref="LocalModel.Id"/>).</summary>
    public IReadOnlySet<string> Ready { get; init; } = new HashSet<string>();

    /// <summary>The part already downloaded of a model started, then stopped, from 0 to 1: its download resumes there.</summary>
    public IReadOnlyDictionary<string, double> Started { get; init; } = new Dictionary<string, double>();

    /// <summary>The model chosen: one of Hoova's (<see cref="LocalModel.Id"/>), or a provider's. Both null: none yet.</summary>
    public string? Local { get; init; }

    public Provider? Remote { get; init; }

    public string? RemoteModel { get; init; }

    /// <summary>The providers whose API key is kept in the Credential Manager.</summary>
    public IReadOnlySet<Provider> SavedKeys { get; init; } = new HashSet<Provider>();

    /// <summary>The preparation of the model chosen, download included, from 0 to 1; null when nothing is prepared.</summary>
    public double? Preparing { get; init; }

    /// <summary>Why the model could not be prepared, in a sentence to show as it is, with <see cref="ISetupActions.Retry"/>.</summary>
    public string? Failure { get; init; }

    /// <summary>The model chosen is ready to explain.</summary>
    public bool ModelReady { get; init; }

    /// <summary><see cref="ExplanationLanguage.TextSetting"/>, or one of <see cref="ExplanationLanguage.Choices"/>.</summary>
    public string Language { get; init; } = ExplanationLanguage.TextSetting;

    /// <summary>An explanation showed during the trial: the gesture works.</summary>
    public bool TrialDone { get; init; }
}

/// <summary>What the welcome window asks of the app (SetupActions in Setup.swift).</summary>
internal interface ISetupActions
{
    /// <summary>Goes to a step, kept to come back there after a relaunch; <see cref="SetupStep.Done"/> ends the welcome.</summary>
    void Go(SetupStep step);

    /// <summary>« Skip » on the first screen: Hoova wakes up without the gesture.</summary>
    void Wake();

    /// <summary>Changes the key of the double tap, at once, as in the settings.</summary>
    void SetTrigger(TriggerKey key);

    void SetStartup(bool on);

    /// <summary>
    /// Uses a model of Hoova. When it is not on this PC, it downloads from Hugging Face after the free room is checked:
    /// the click is the consent, and the view shows the name, the source and the size before.
    /// </summary>
    void UseLocal(string id);

    /// <summary>
    /// Checks the key with a very small request, then uses this external model (an empty name: its default model; an
    /// empty key: the one kept). Returns the sentence to show, or null.
    /// </summary>
    Task<string?> UseRemote(Provider provider, string model, string key);

    /// <summary>Resumes the preparation of the model after a failure: the download starts again where it stopped.</summary>
    void Retry();

    void SetLanguage(string setting);

    /// <summary>Opens the settings window (to set a shortcut, for instance).</summary>
    void OpenSettings();
}
