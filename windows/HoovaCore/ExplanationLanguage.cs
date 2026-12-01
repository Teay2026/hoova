using System.Globalization;

namespace Hoova.Core;

/// <summary>Recognizes the language of a text.</summary>
public interface ILanguageRecognizer
{
    /// <summary>The language code of the text ("fr", "zh-Hans"…) when recognized with assurance; null otherwise.</summary>
    string? Recognize(string text);
}

/// <summary>
/// The language of the explanations: the context's, or one the user chose (ExplanationLanguage.swift). Never the term's:
/// an English word in a French page is explained in French.
/// </summary>
/// <param name="recognizer">The language recognizer.</param>
/// <param name="setting">The setting: <see cref="TextSetting"/> for the language of the text, or a language code.</param>
/// <param name="systemLanguage">The language of the system, when the context is too short to tell.</param>
public sealed class ExplanationLanguage(ILanguageRecognizer recognizer, Func<string>? setting = null, Func<string>? systemLanguage = null)
{
    /// <summary>The setting "the language of the text", the default one.</summary>
    public const string TextSetting = "text";

    /// <summary>The languages offered besides the language of the text: those of the bench.</summary>
    public static IReadOnlyList<string> Choices { get; } = ["fr", "en", "es", "de", "it", "pt", "zh-Hans", "ja"];

    private readonly Func<string> setting = setting ?? (() => TextSetting);
    private readonly Func<string> systemLanguage = systemLanguage ?? SystemLanguage;

    /// <summary>The language to explain this term in: the setting's, otherwise the context's, otherwise the system's.</summary>
    public string Code(Capture capture)
    {
        var chosen = setting();
        return chosen != TextSetting ? chosen : Context(capture) ?? systemLanguage();
    }

    /// <summary>
    /// The language of the context: first the text around the passage (1,500 characters before, 500 after), then the passage
    /// without the term, then the whole passage when the term is less than half of it, then with the title.
    /// </summary>
    public string? Context(Capture capture)
    {
        var parts = new List<string>(2);
        if (capture.Before is { } before) parts.Add(Graphemes.Suffix(before, 1_500));
        if (capture.After is { } after) parts.Add(Graphemes.Prefix(after, 500));
        if (recognizer.Recognize(string.Join('\n', parts)) is { } around) return around;
        var passage = capture.Term.Length == 0 ? capture.Context : capture.Context.Replace(capture.Term, " ", StringComparison.Ordinal);
        if (recognizer.Recognize(passage) is { } withoutTerm) return withoutTerm;
        if (Graphemes.Count(capture.Term) * 2 < Graphemes.Count(capture.Context) && recognizer.Recognize(capture.Context) is { } whole)
            return whole;
        return capture.Title is { } title ? recognizer.Recognize(passage + "\n" + title) : null;
    }

    /// <summary>The language of the passage itself; the title helps only when the passage alone is too short.</summary>
    public string? Passage(Capture capture) =>
        recognizer.Recognize(capture.Context)
        ?? (capture.Title is { } title ? recognizer.Recognize(capture.Context + "\n" + title) : null);

    /// <summary>The name of a language in English, for the prompt, as macOS writes it ("French", "Simplified Chinese").</summary>
    public static string Name(string code) => Names.TryGetValue(code, out var name) ? name : code;

    /// <summary>The first language of the system, as a code like the recognizer's.</summary>
    public static string SystemLanguage()
    {
        var culture = CultureInfo.CurrentUICulture;
        if (culture.Name.Length == 0) return "en";
        if (culture.TwoLetterISOLanguageName == "zh")
        {
            var name = culture.Name;
            return name.Contains("Hant", StringComparison.Ordinal) || name.EndsWith("-TW", StringComparison.Ordinal)
                || name.EndsWith("-HK", StringComparison.Ordinal) || name.EndsWith("-MO", StringComparison.Ordinal)
                ? "zh-Hant" : "zh-Hans";
        }
        return culture.TwoLetterISOLanguageName;
    }

    /// <summary>
    /// Until shared/language-names.json comes from the Mac: the names macOS gives the languages the recognizer can return
    /// and the languages offered.
    /// </summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["fr"] = "French", ["en"] = "English", ["es"] = "Spanish", ["de"] = "German", ["it"] = "Italian",
        ["pt"] = "Portuguese", ["nl"] = "Dutch", ["ja"] = "Japanese", ["ko"] = "Korean", ["zh"] = "Chinese",
        ["zh-Hans"] = "Simplified Chinese", ["zh-Hant"] = "Traditional Chinese", ["ru"] = "Russian", ["uk"] = "Ukrainian",
        ["ar"] = "Arabic", ["he"] = "Hebrew", ["hi"] = "Hindi", ["th"] = "Thai", ["el"] = "Greek", ["tr"] = "Turkish",
        ["pl"] = "Polish", ["sv"] = "Swedish", ["da"] = "Danish", ["fi"] = "Finnish", ["nb"] = "Norwegian Bokmål",
        ["cs"] = "Czech", ["ro"] = "Romanian", ["hu"] = "Hungarian", ["id"] = "Indonesian", ["vi"] = "Vietnamese",
        ["ca"] = "Catalan",
    };
}
