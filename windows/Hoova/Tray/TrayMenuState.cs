namespace Hoova.Tray;

/// <summary>Where the model is, for its line in the menu (modelStatus in AppDelegate.swift).</summary>
internal enum ModelStatus
{
    /// <summary>The model is coming into memory: « Se charge… ».</summary>
    Loading,

    /// <summary>The model answers, or will as soon as it is asked: « Prête ».</summary>
    Ready,

    /// <summary>No model chosen, or its file is not on this PC: « À choisir ».</summary>
    Missing,

    /// <summary>The model cannot answer; <see cref="TrayMenuState.ModelFailure"/> says why: « Indisponible ».</summary>
    Failed,
}

/// <summary>
/// What the menu of the icon shows, as menuNeedsUpdate in AppDelegate.swift builds it on the Mac: the header (Hoova, the
/// logo and the gesture), « Terminer l'installation… » while the welcome is not finished, the line of the model and its
/// status, « À propos de Hoova », « Paramètres… », « Signaler un problème… » (Windows only), then « Quitter Hoova ». Made
/// by the app each time the menu opens.
/// </summary>
internal sealed record TrayMenuState
{
    /// <summary>The gesture, for the reminder in the header.</summary>
    public string Gesture { get; init; } = "Ctrl Ctrl";

    /// <summary>The welcome is not finished: the menu offers to finish it.</summary>
    public bool SetupPending { get; init; }

    /// <summary>The name of the model (« Gemma 4 E2B »); null when none is chosen: the line then says « IA ».</summary>
    public string? ModelName { get; init; }

    /// <summary>The model is a provider's (« IA externe »), not this PC's (« IA locale »).</summary>
    public bool RemoteModel { get; init; }

    public ModelStatus ModelStatus { get; init; }

    /// <summary>Why the model cannot answer, in a sentence, under its line; null otherwise.</summary>
    public string? ModelFailure { get; init; }

    /// <summary>The settings window exists yet: until then, its line is greyed out.</summary>
    public bool CanOpenSettings { get; init; }

    /// <summary>« À propos de Hoova » exists yet: until then, its line is greyed out.</summary>
    public bool CanOpenAbout { get; init; }
}

/// <summary>What the lines of the menu do. The menu closes first, then the action runs.</summary>
internal interface ITrayMenuActions
{
    /// <summary>« Terminer l'installation… », and the line of the model when none is chosen: the welcome window.</summary>
    void FinishSetup();

    void About();

    void Settings();

    /// <summary>
    /// « Signaler un problème… »: Hoova's GitHub issues, in the browser, to report a wrong or inappropriate explanation
    /// (Microsoft Store policy 11.16).
    /// </summary>
    void ReportProblem();

    void Quit();
}
