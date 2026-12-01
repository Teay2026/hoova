using System.Globalization;
using System.Text.RegularExpressions;
using Hoova.Core;
using Hoova.Views;

namespace Hoova;

/// <summary>
/// The app's own sentences, outside the views: the reasons of a failure, and the window titles. The French and the English
/// are the Mac's (Resources/Localizable.xcstrings), with the words of Windows: PC for Mac, the Credential Manager for the
/// keychain. A sentence the Mac does not have is marked "Windows only". The language is the views' (<see cref="CardText.French"/>).
/// </summary>
internal static partial class AppText
{
    private static bool French => CardText.French;

    public static string SettingsTitle => French ? "Paramètres de Hoova" : "Hoova settings";

    /// <summary>« Choisis d'abord un modèle : menu de Hoova, « Terminer l'installation ». »</summary>
    public static string PickModelFirst => French
        ? "Choisis d'abord un modèle : menu de Hoova, « Terminer l'installation »."
        : "Pick a model first. Open the Hoova menu and choose Finish setup.";

    public static string NeedKey(string provider) => French
        ? $"Il faut une clé API : tu la trouves dans ton compte {provider}, rubrique des clés API."
        : $"You'll need an API key. You can find it in your {provider} account, under API keys.";

    public static string Unreachable(string provider) => French
        ? $"Pas de connexion à Internet : {provider} est injoignable."
        : $"Can't reach {provider}. Check your Internet connection.";

    /// <summary>Windows only: another app has the shortcut already.</summary>
    public static string ShortcutTaken => French
        ? "Ce raccourci est déjà pris par une autre app : choisis-en un autre."
        : "Another app already uses this shortcut. Choose another one.";

    /// <summary>
    /// Why an engine failed, in the Mac's sentence; null when there is nothing to say beyond « Je n'ai pas réussi » (the
    /// local model's own failures, which the Mac has not).
    /// </summary>
    /// <param name="provider">The provider's name, for an external model.</param>
    /// <param name="model">The model asked of the provider.</param>
    public static string? Failure(EngineException e, string? provider = null, string? model = null)
    {
        string name = provider ?? "";
        return e.Error switch
        {
            EngineError.NoModel or EngineError.ModelMissing => PickModelFirst,
            EngineError.Offline when provider is null || provider == Provider.Ollama.Name() => French
                ? "Ollama ne répond pas : ouvre-le sur ce PC, puis réessaie."
                : "Ollama isn't responding. Open it on this PC and try again.",
            EngineError.Offline => Unreachable(name),
            EngineError.KeyRefused => French ? $"{name} refuse la clé API." : $"{name} didn't accept the API key.",
            EngineError.CreditExhausted => French ? $"Le crédit est épuisé chez {name}." : $"You're out of credit with {name}.",
            EngineError.ModelNotFound => French
                ? $"Le modèle « {model} » n'existe pas chez {name}."
                : $"{name} has no model called “{model}”.",
            EngineError.RateLimited => French
                ? $"{name} refuse pour l'instant : trop de demandes, ou crédit épuisé."
                : $"{name} is turning requests away for now. You may have sent too many, or run out of credit.",
            EngineError.ProviderUnavailable or EngineError.ProviderError => French
                ? $"{name} ne répond pas pour l'instant."
                : $"{name} isn't responding right now.",
            EngineError.DiskFull => French
                ? "Le disque est plein. Libère de la place, puis réessaie : le téléchargement reprendra là où il en était."
                : "Your disk is full. Free up some space and try again. The download will pick up where it left off.",
            EngineError.DownloadDamaged => French
                ? "Un fichier du modèle est arrivé abîmé. Réessaie : il sera téléchargé de nouveau."
                : "A model file got damaged on the way. Try again and I'll download it fresh.",
            EngineError.DownloadFailed when HttpError().Match(e.Message) is { Success: true } error => French
                ? $"Hugging Face ne donne pas le modèle pour l'instant (erreur {error.Groups[1].Value}). Réessaie plus tard."
                : $"Hugging Face isn't serving the model right now (error {error.Groups[1].Value}). Try again later.",
            EngineError.DownloadFailed => DownloadStopped,
            _ => null,
        };
    }

    public static string DownloadStopped => French
        ? "Le téléchargement s'est arrêté : la connexion à Internet est coupée. Réessaie : il reprendra là où il en était."
        : "The download stopped because your Internet connection dropped. Try again and it'll pick up where it left off.";

    /// <summary>The status code in the core's sentence about Hugging Face.</summary>
    [GeneratedRegex(@"\(erreur (\d+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex HttpError();

    /// <summary>
    /// The language of Hoova: Windows', with English as the base, as on the Mac. The development builds speak English on
    /// this PC, as the tests are made in English first (9 November), unless HoovaDev\language.txt says "fr".
    /// </summary>
    public static bool WindowsSpeaksFrench()
    {
#if DEBUG
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "HoovaDev", "language.txt");
        return File.Exists(file) && File.ReadAllText(file).Trim() == "fr";
#else
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
#endif
    }
}
