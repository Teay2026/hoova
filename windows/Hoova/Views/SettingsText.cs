using System.Globalization;
using Hoova.Core;
using Hoova.Gesture;

namespace Hoova.Views;

/// <summary>
/// The words of the settings window: the Mac's texts, French and English, as its catalog has them, with only the words of
/// the Mac changed for those of Windows (PC, Recycle Bin, Credential Manager, notification area) and a capital on the first
/// word only, as Windows writes. The few texts the Mac has no equivalent for are marked « Windows only ».
/// </summary>
internal static class SettingsText
{
    private static bool French => CardText.French;

    public static string ShortcutSection => French ? "Raccourci" : "Shortcut";

    public static string DoubleTap => French ? "Double appui sur" : "Double-tap";

    public static string DoubleTapNote => French
        ? "Le double appui commence à lire dès le premier appui : c'est le plus rapide."
        : "Double-tap is the fastest: I start reading on your first tap.";

    /// <summary>Windows only: the keys of the double tap that Windows offers.</summary>
    public static string Key(TriggerKey key) => key switch
    {
        TriggerKey.LeftControl => French ? "Ctrl gauche" : "Left Ctrl",
        TriggerKey.RightControl => French ? "Ctrl droit" : "Right Ctrl",
        TriggerKey.Shift => French ? "Maj" : "Shift",
        _ => "Ctrl",
    };

    public static string OrShortcut => French ? "Ou un raccourci" : "Or use a shortcut";

    /// <summary>The button of the recorder of the Mac (KeyboardShortcuts): « Record Shortcut ».</summary>
    public static string Record => French ? "Enregistrer le raccourci" : "Record shortcut";

    /// <summary>Windows only: the cross that removes the shortcut.</summary>
    public static string RemoveShortcut => French ? "Supprimer le raccourci" : "Remove shortcut";

    /// <summary>Windows only: the recorder of the Mac comes from a package; this one says which keys it takes.</summary>
    public static string RecorderHint => French
        ? "Appuie sur les touches ensemble, avec Ctrl, Alt ou la touche Windows."
        : "Press the keys together, with Ctrl, Alt or the Windows key.";

    public static string Cancel => French ? "Annuler" : "Cancel";

    public static string ModelSection => French ? "Modèle" : "Model";

    public static string InUse => French ? "Utilisé" : "In use";

    public static string Use => French ? "Utiliser" : "Use";

    public static string Download => French ? "Télécharger…" : "Download…";

    public static string Trash => French ? "Mettre à la corbeille" : "Move to Recycle Bin";

    public static string OnThisPc(long bytes) => French ? $"{Size(bytes)} sur ce PC" : $"{Size(bytes)} on this PC";

    public static string ToDownload(long bytes) => French ? $"{Size(bytes)} à télécharger" : $"{Size(bytes)} download";

    public static string Preparing(double progress) =>
        French ? $"Se prépare… {Math.Round(progress * 100)}\u00A0%" : $"Preparing… {Math.Round(progress * 100)}%";

    public static string External => French ? "Modèle externe" : "External model";

    public static string ExternalNote => French
        ? "Le texte lu part chez le fournisseur choisi, avec ta clé API."
        : "What you read goes to the provider you choose, with your API key.";

    public static string Choose => French ? "Choisir…" : "Choose…";

    public static string UseProvider(Provider provider) => French ? $"Utiliser {provider.Name()}" : $"Use {provider.Name()}";

    public static string ProviderNote(Provider provider) => provider.IsLocal()
        ? French
            ? "Ollama fait tourner le modèle sur ce PC. Indique un modèle déjà téléchargé dans Ollama."
            : "Ollama runs the model right on this PC. Enter a model you've already downloaded in Ollama."
        : French
            ? $"Pour chaque explication, Hoova enverra à {provider.Name()} le terme, le passage autour et le titre de la page. Ta clé reste dans le Gestionnaire d'identification de Windows."
            : $"Each time you ask, Hoova sends {provider.Name()} the word, the text around it, and the page title. Your key stays in Windows Credential Manager.";

    public static string ModelField => French ? "Modèle" : "Model";

    public static string KeyField => French ? "Clé API" : "API key";

    public static string PasteHere => French ? "à coller ici" : "Paste your key here";

    public static string KeySaved => French ? "déjà enregistrée" : "Already saved";

    /// <summary>While the key and the model are checked: « Je vérifie ta clé… », or « Je vérifie… » for Ollama, without a key.</summary>
    public static string Checking(Provider provider) => provider.IsLocal()
        ? French ? "Je vérifie…" : "Checking…"
        : French ? "Je vérifie ta clé…" : "Checking your key…";

    public static string DownloadTitle(LocalModel model) => French ? $"Télécharger {model.Name} ?" : $"Download {model.Name}?";

    /// <summary>
    /// The Mac's sentence, with the notification area for the menu bar. On the Mac, Hoova keeps only the text part of what
    /// it downloads; on Windows, it downloads only that part (the GGUF of the language model, without its vision file).
    /// </summary>
    public static string DownloadNote(LocalModel model) => French
        ? $"{Size(model.Size)} depuis Hugging Face ({model.Repository}). Hoova n'en télécharge que la partie texte, et la mascotte de la zone de notification montre l'avancement."
        : $"{Size(model.Size)} from Hugging Face ({model.Repository}). Hoova only downloads the text part, and the mascot in the notification area shows how it's going.";

    public static string DownloadButton => French ? "Télécharger" : "Download";

    public static string LanguageSection => French ? "Langue des explications" : "Explanation language";

    public static string Language => French ? "Langue" : "Language";

    public static string SameAsText => French ? "Langue du texte" : "Same as the text";

    /// <summary>A language in its own name, with a capital, as on the Mac: « Français », « English », « 日本語 ».</summary>
    public static string NativeName(string code)
    {
        try
        {
            string name = new CultureInfo(code).NativeName;
            return name.Length == 0 ? code : char.ToUpper(name[0], CultureInfo.GetCultureInfo(code)) + name[1..];
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    public static string StartupSection => French ? "Démarrage" : "Startup";

    public static string OpenAtStartup => French ? "Ouvrir Hoova au démarrage du PC" : "Open Hoova at login";

    /// <summary>Windows only: the startup task turned off in the settings of Windows, which only they can turn back on.</summary>
    public static string OffInWindows => French
        ? "Coupé dans les Paramètres de Windows : rallume-le dans Applications > Démarrage."
        : "Turned off in Windows Settings. Turn it back on in Apps > Startup.";

    /// <summary>Windows only: the startup task decided by the organization's policy.</summary>
    public static string ByPolicy => French ? "Décidé par ton organisation." : "Set by your organization.";

    /// <summary>A size in decimal units, as the Mac writes it: « 2,8 Go », « 2.8 GB ».</summary>
    public static string Size(long bytes)
    {
        var culture = French ? CultureInfo.GetCultureInfo("fr-FR") : CultureInfo.GetCultureInfo("en-US");
        double gigabytes = bytes / 1e9;
        return gigabytes >= 1
            ? (gigabytes.ToString(gigabytes >= 100 ? "0" : "0.0", culture) + (French ? "\u00A0Go" : " GB"))
            : ((bytes / 1e6).ToString("0", culture) + (French ? "\u00A0Mo" : " MB"));
    }
}
