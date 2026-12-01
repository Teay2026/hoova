using System.Globalization;

namespace Hoova.Views;

/// <summary>
/// The words of the card: French, the source language as on the Mac, and its English, rewritten (the Mac's catalog).
/// They live here until the Windows app reads its strings from its resources.
/// </summary>
internal static class CardText
{
    /// <summary>French when Windows speaks French; English otherwise.</summary>
    public static bool French { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";

    /// <summary>Before the title of the page, in the line above the term: « Dans « titre » ».</summary>
    public static string ContextStart => French ? "Dans «" : "In “";

    /// <summary>The space after « in French: XAML drops a space at the end of a text, so it goes before the title.</summary>
    public static string ContextGap => French ? "\u00A0" : "";

    public static string ContextEnd => French ? " »" : "”";

    public static string Model => French ? "IA" : "AI";

    public static string Unsure => French ? "IA, à vérifier" : "AI, double-check";

    public static string Document => "Document";

    public static string Dictionary => French ? "Dictionnaire" : "Dictionary";

    public static string NoAnswer => French ? "Je n'ai pas de réponse pour ce mot." : "I don't have an answer for this one.";

    public static string WakingUp => French ? "Je me réveille…" : "Waking up…";

    public static string FewSeconds => French ? "Quelques secondes, j'arrive." : "Give me a few seconds.";

    public static string LearningToRead => French ? "J'apprends à lire ton écran…" : "Learning to read your screen…";

    public static string NothingFound => French ? "Je ne vois pas de texte ici" : "I can't see any text here";

    public static string Blank => French ? "Je ne peux pas lire cette image" : "I can't read this image";

    public static string ProtectedVideo => French
        ? "Si c'est une vidéo protégée (Netflix, Udemy…), survole plutôt ses sous-titres ou sa transcription."
        : "If it's a protected video (Netflix, Udemy…), try hovering over its subtitles or transcript instead.";

    public static string Failed => French ? "Je n'ai pas réussi" : "That didn't work";

    public static string HoverThen(string gesture) =>
        French ? $"Survole ou sélectionne un mot, puis {gesture}." : $"Hover over a word or select it, then {gesture}.";

    public static string TryAgain(string gesture) => French ? $"Réessaie avec {gesture}." : $"Try again with {gesture}.";
}
