using System.Globalization;
using Hoova.Core;

namespace Hoova.Views;

/// <summary>
/// The words of the welcome window: the Mac's texts (SetupWindow.swift and its catalog), French and English as they are,
/// with only the words of the Mac changed for those of Windows (PC, Ctrl, notification area, Credential Manager) and a
/// capital on the first word only. The texts the Mac has no equivalent for are marked « Windows only ».
/// </summary>
internal static class SetupText
{
    private static bool French => CardText.French;

    /// <summary>A space that never breaks a line.</summary>
    private static readonly string Nbsp = ((char)0xA0).ToString();

    public static string Sleeping => French ? Fr("Chut… je dors encore") : "Shh… still sleeping";

    public static string WakeMe(string key) => French ? Fr($"Pour me réveiller, tape deux fois sur {key}.") : $"Tap {key} twice to wake me up.";

    public static string Knock(string key) =>
        French ? Fr($"{key} puis {key}, vite, comme on frappe à une porte.") : $"{key} then {key}, quick, like knocking on a door.";

    public static string Skip => French ? Fr("Passer") : "Skip";

    /// <summary>Before the logo: « Salut, je suis hoova. ».</summary>
    public static string Hello => French ? Fr("Salut, je suis ") : "Hi, I'm ";

    public static string HowToCall(string key) => French
        ? Fr($"C'est ce geste qui m'appelle : survole un mot, ou sélectionne-le, puis {key} {key}. Je te l'explique dans son contexte.")
        : $"That's how you call me: hover over a word or select it, then tap {key} {key}. I'll explain it in context.";

    public static string OtherKey => French ? Fr("Une autre touche ?") : "Prefer another key?";

    public static string ShortcutInSettings => French
        ? Fr("Tu pourras aussi choisir un raccourci dans les paramètres.")
        : "You can also set a shortcut in Settings.";

    /// <summary>The word of <see cref="ShortcutInSettings"/> that opens the settings: a link, on Windows only.</summary>
    public static string SettingsWord => French ? Fr("paramètres") : "Settings";

    /// <summary>The name of the choice of the key, for screen readers.</summary>
    public static string TriggerChoice => French ? Fr("Touche du double appui") : "Double-tap key";

    /// <summary>Windows only: PowerToys' Find My Mouse also answers a double tap on the left Ctrl.</summary>
    public static string PowerToys => French
        ? Fr("PowerToys répond aussi à un double appui sur Ctrl gauche (Find My Mouse). Choisis plutôt Ctrl droit.")
        : "PowerToys also answers a double tap on Left Ctrl (Find My Mouse). Pick Right Ctrl instead.";

    public static string Continue => French ? Fr("Continuer") : "Continue";

    public static string Back => French ? Fr("Retour") : "Back";

    public static string Done => French ? Fr("Terminer") : "Done";

    public static string ModelTitle => French ? Fr("Où vit mon esprit ?") : "Where should my mind live?";

    public static string ModelNote => French
        ? Fr("C'est lui qui écrit mes explications. Choisis-en un : tu pourras en changer dans les paramètres.")
        : "That's what writes my explanations. Pick one, and switch anytime in Settings.";

    /// <summary>Windows only, for now: under the choice of the model, what an explanation is not (the legal review of 1 December 2026).</summary>
    public static string AiDisclaimer => French
        ? Fr("Mes explications sont écrites par une IA et peuvent être fausses. Ce n'est pas un avis médical, juridique ou financier.")
        : "My explanations are written by AI and can be wrong. They're not medical, legal or financial advice.";

    public static string Tagline(LocalModel model) => model.Id == "e4b"
        ? French ? Fr("La pleine lune, le plus juste") : "Full moon, the most accurate"
        : French ? Fr("Le quartier, plus léger") : "Half moon, lighter";

    public static string External => French ? Fr("Modèle externe") : "External model";

    public static string ExternalTagline => French ? Fr("Dans les nuages, avec ta clé") : "In the clouds, with your key";

    public static string OnYourPc(long bytes) => French ? Fr($"{Bytes(bytes)} sur ton PC") : $"{Bytes(bytes)} on your PC";

    public static string ToDownload(long bytes) => French ? Fr($"{Bytes(bytes)} à télécharger") : $"{Bytes(bytes)} download";

    public static string Started(long bytes, double part) => French
        ? Fr($"{Bytes(bytes)} à télécharger, {Percent(part)} déjà là")
        : $"{Bytes(bytes)} download, {Percent(part)} already here";

    public static string FreedWhenIdle(long bytes) => French ? Fr($"{Bytes(bytes)}, libérés au repos") : $"{Bytes(bytes)}, freed when idle";

    public static string Heavy(long bytes, long memory) => French
        ? Fr($"{Bytes(bytes)} : lourd pour {Gigabytes(memory)} Go")
        : $"{Bytes(bytes)}, a lot for {Gigabytes(memory)} GB of memory";

    public static string FirstWord(TimeSpan time) => French ? Fr($"Premier mot en {Seconds(time)}") : $"First word in {Seconds(time)}";

    public static string MostAccurate => French ? Fr("Le plus juste") : "Most accurate";

    public static string MoreMistakes => French ? Fr("Se trompe plus souvent") : "Makes more mistakes";

    public static string StaysOnPc => French ? Fr("Tout reste sur ton PC") : "Everything stays on your PC";

    public static string Free => French ? Fr("Gratuit") : "Free";

    public static string NothingToDownload => French ? Fr("Rien à télécharger") : "Nothing to download";

    public static string NextToNothing => French ? Fr("Presque rien") : "Next to nothing";

    public static string DependsOnConnection => French ? Fr("Selon ton réseau") : "Depends on your connection";

    public static string VeryAccurate => French ? Fr("Très juste") : "Very accurate";

    public static string GoesToProvider => French ? Fr("Le texte lu part chez le fournisseur") : "What you read goes to the provider";

    public static string DependsOnProvider => French ? Fr("Selon le fournisseur") : "Depends on the provider";

    public static string AlreadyHere => French ? Fr("Déjà sur ton PC : rien à télécharger.") : "Already on your PC. Nothing to download.";

    public static string NeedsSpace(long needed, long free) => French
        ? Fr($"Il te faut {Bytes(needed)} de libre, il t'en reste {Bytes(free)} : fais de la place, ou choisis un esprit plus léger.")
        : $"This needs {Bytes(needed)} of free space and you have {Bytes(free)}. Free up some room, or pick a lighter mind.";

    public static string FromHuggingFace(LocalModel model, long free) => French
        ? Fr($"{model.Name}, {Bytes(model.Size)} depuis Hugging Face, une seule fois. Il te reste {Bytes(free)} de libre.")
        : $"{model.Name}, a one-time {Bytes(model.Size)} download from Hugging Face. You have {Bytes(free)} free.";

    public static string TryAgain => French ? Fr("Réessayer") : "Try again";

    public static string Resume => French ? Fr("Reprendre") : "Resume";

    public static string Download => French ? Fr("Télécharger") : "Download";

    public static string Provider => French ? Fr("Fournisseur") : "Provider";

    public static string Model => French ? Fr("Modèle") : "Model";

    public static string PasteKey => French ? Fr("Colle ta clé API ici") : "Paste your API key here";

    public static string CheckingKey => French ? Fr("Je vérifie ta clé…") : "Checking your key…";

    /// <summary>The main button while the key is checked.</summary>
    public static string Checking => French ? Fr("Je vérifie…") : "Checking…";

    public static string Using(string remote) => French ? Fr($"Utilisé : {remote}") : $"Using {remote}";

    public static string OllamaHere => French ? Fr("Ollama fait tourner le modèle sur ce PC.") : "Ollama runs the model right on this PC.";

    public static string KeyStays => French
        ? Fr("Ta clé reste dans le Gestionnaire d'identification de Windows.")
        : "Your key stays in Windows Credential Manager.";

    public static string LanguageTitle => French ? Fr("Dans quelle langue je t'explique ?") : "What language should I explain in?";

    public static string LanguageNote => French
        ? Fr("Je peux t'expliquer un mot dans la langue de la page, ou toujours dans la même.")
        : "I can explain words in the page's own language, or always in one language.";

    public static string FollowsText => French ? Fr("Dans la langue de ce que tu lis") : "In the language you're reading";

    public static string FollowsTextNote => French ? Fr("Une page en anglais ? Je t'explique en anglais.") : "A page in French? I'll explain in French.";

    public static string Always => French ? Fr("Toujours en") : "Always in";

    public static string AlwaysNote => French ? Fr("Pratique pour lire une langue que tu apprends.") : "Great for reading a language you're learning.";

    /// <summary>The name of the choice of the language, for screen readers.</summary>
    public static string LanguageChoice => French ? Fr("Langue des explications") : "Explanation language";

    public static string Filling(double part) => French ? Fr($"Ma lune se remplit… {Percent(part)}") : $"Filling my moon… {Percent(part)}";

    /// <summary>« Gemma 4 E2B : 1,1 Go sur 2,8 Go ».</summary>
    public static string Progress(LocalModel model, long done) => French
        ? Fr($"{model.Name} : {Bytes(done)} sur {Bytes(model.Size)}")
        : $"{model.Name}: {Bytes(done)} of {Bytes(model.Size)}";

    public static string MinutesLeft(int minutes) => French ? Fr($"encore {minutes} min environ") : $"about {minutes} min left";

    public static string LessThanAMinute => French ? Fr("encore moins d'une minute") : "less than a minute left";

    /// <summary>The model is chosen and comes into memory, with nothing to download.</summary>
    public static string Waking => French ? Fr("Je me réveille…") : "Waking up…";

    public static string FewSeconds => French ? Fr("Quelques secondes, j'arrive.") : "Give me a few seconds.";

    public static string WakingSoon => French ? Fr("Je me réveille… Quelques secondes, j'arrive.") : "Waking up… Give me a few seconds.";

    public static string Ready(LocalModel model) => French ? Fr($"C'est prêt : {model.Name} est sur ton PC.") : $"All set! {model.Name} is on your PC.";

    public static string YourTurn => French ? Fr("À toi de jouer") : "Your turn";

    public static string FullMoon => French ? Fr("Pleine lune !") : "Full moon!";

    /// <summary>The word of the trial: « avocat » in French, « date » in English, two meanings each.</summary>
    public static string TrialWord => French ? Fr("avocat") : "date";

    public static string HoverThen(string key) => French
        ? Fr($"Survole « {TrialWord} », puis tape deux fois sur {key}.")
        : $"Hover over “{TrialWord}”, then tap {key} twice.";

    public static string FirstSentence => French ? Fr("Pour son divorce, Léa a pris un bon avocat.") : "On Friday, Lea has a date with Sam at the movies.";

    public static string SecondSentence => French ? Fr("À l'apéro, elle a coupé un avocat bien mûr.") : "With her tea, she ate a sweet, sticky date.";

    public static string TwoMeanings => French ? Fr("Le même mot, deux sens : je lis la phrase autour.") : "Same word, two meanings. I read the sentence around it.";

    public static string TryTheOther => French
        ? Fr("Essaie l'autre phrase. Et explique deux mots de suite… tu verras.")
        : "Now try the other sentence. Then explain two words in a row… you'll see.";

    public static string StillFilling(double part) => French
        ? Fr($"Ma lune se remplit encore ({Percent(part)}) : tu pourras essayer dans un instant.")
        : $"My moon is still filling up ({Percent(part)}). You can try in a moment.";

    /// <summary>The Mac's « Tu sais tout. Je t'attends là-haut, dans la barre des menus. », with the notification area, below.</summary>
    public static string AllSet => French
        ? Fr("Tu sais tout. Je t'attends dans la zone de notification.")
        : "You're all set. I'll be waiting in the notification area.";

    public static string OpenAtLogin => SettingsText.OpenAtStartup;

    public static string Step(int step, int count) => French ? Fr($"Étape {step} sur {count}") : $"Step {step} of {count}";

    public static string Bytes(long bytes) => SettingsText.Size(bytes);

    /// <summary>The memory of the PC as it is sold: in gibibytes, rounded (16 for 16 GiB, even with a little less usable).</summary>
    public static long Gigabytes(long bytes) => (long)Math.Round(bytes / (double)(1L << 30));

    public static string Percent(double part) =>
        French ? Fr($"{Math.Round(part * 100)} %") : $"{Math.Round(part * 100)}%";

    public static string Seconds(TimeSpan time) =>
        time.TotalSeconds.ToString("0.0", French ? CultureInfo.GetCultureInfo("fr-FR") : CultureInfo.GetCultureInfo("en-US"))
        + (French ? Fr(" s") : " s");

    /// <summary>
    /// French typography, as the Mac writes it: the space before « : ? ! % », and inside « », never breaks the line.
    /// </summary>
    private static string Fr(string text) => text
        .Replace(" :", Nbsp + ":").Replace(" ?", Nbsp + "?").Replace(" !", Nbsp + "!").Replace(" %", Nbsp + "%")
        .Replace("« ", "«" + Nbsp).Replace(" »", Nbsp + "»");
}
