using Hoova.Core;
using Hoova.Gesture;

namespace Hoova.Settings;

/// <summary>Whether Hoova opens when Windows starts (a startup task of the package).</summary>
internal enum StartupState
{
    Off,
    On,

    /// <summary>Turned off in the settings of Windows (Apps > Startup): only the user can turn it back on there.</summary>
    OffInWindows,

    /// <summary>Decided by the organization's policy: the switch shows it, and cannot change it.</summary>
    ByPolicy,
}

/// <summary>
/// What the settings window shows (SettingsState in SettingsWindow.swift): the same settings as the Mac, with the keys of
/// Windows. The app makes a new one each time something changes (a choice, a download that moves) and gives it to the view.
/// </summary>
internal sealed record SettingsState
{
    public TriggerKey TriggerKey { get; init; }

    /// <summary>The classic shortcut, besides the double tap; null when there is none, the default.</summary>
    public Shortcut? Shortcut { get; init; }

    /// <summary><see cref="ExplanationLanguage.TextSetting"/> for the language of the text, or one of its <see cref="ExplanationLanguage.Choices"/>.</summary>
    public string Language { get; init; } = ExplanationLanguage.TextSetting;

    public StartupState Startup { get; init; }

    /// <summary>The model of Hoova in use on this PC (<see cref="LocalModel.Id"/>); null when an external model is used.</summary>
    public string? Local { get; init; }

    /// <summary>The external model in use, and its name; null when a model of Hoova is used.</summary>
    public Provider? Remote { get; init; }

    public string? RemoteModel { get; init; }

    /// <summary>The providers whose API key is kept in the Credential Manager: their key field says so.</summary>
    public IReadOnlySet<Provider> SavedKeys { get; init; } = new HashSet<Provider>();

    /// <summary>The models of Hoova on this PC (<see cref="LocalModel.Id"/>), with the room they take, in bytes.</summary>
    public IReadOnlyDictionary<string, long> Sizes { get; init; } = new Dictionary<string, long>();

    /// <summary>The model being downloaded (<see cref="LocalModel.Id"/>), and how far, from 0 to 1.</summary>
    public string? Preparing { get; init; }

    public double Progress { get; init; }

    /// <summary>Why the last download stopped, in a sentence: choosing the model again resumes it.</summary>
    public string? Failure { get; init; }
}

/// <summary>
/// What the settings window asks of the app (SettingsActions in SettingsWindow.swift). Each setting counts at once,
/// without relaunching. The dialogs (the API key, the confirmation before a download) are the view's.
/// </summary>
internal interface ISettingsActions
{
    void Trigger(TriggerKey key);

    /// <summary>The classic shortcut, or null to remove it. Returns why it cannot be used (already taken), or null.</summary>
    string? Shortcut(Shortcut? shortcut);

    void Language(string setting);

    void Startup(bool on);

    /// <summary>Uses a model of Hoova; it downloads first when it is not on this PC (the view confirms before).</summary>
    void UseLocal(string id);

    /// <summary>A model of Hoova goes to the Recycle Bin. The one in use cannot.</summary>
    void Trash(string id);

    /// <summary>
    /// Checks the key and the model with a very small request, keeps them, then uses this external model. An empty model
    /// takes the provider's default, an empty key the one kept. Returns why it failed, in a sentence, or null.
    /// </summary>
    Task<string?> UseRemote(Provider provider, string model, string key);
}
