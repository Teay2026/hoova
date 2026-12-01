using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Hoova.Core;

/// <summary>
/// Reliable sources given to the model before it answers, so that it rewords instead of inventing (Grounding.swift).
/// Windows has no dictionary yet: only an acronym's long form, found in the document.
/// </summary>
public sealed record Grounding(string? FromDocument = null, string? FromDictionary = null)
{
    public static Grounding None { get; } = new();

    public static Grounding Find(Capture capture)
    {
        if (!Acronyms.IsAcronym(capture.Term)) return None;
        var longForm = Acronyms.LongForm(capture.Term, capture.DocumentText ?? "")
            ?? Acronyms.LongForm(capture.Term, capture.Context);
        return longForm is null ? None : new Grounding(FromDocument: $"{capture.Term} = {longForm}");
    }

    /// <summary>Where the explanation really comes from: the dictionary only counts when the model used it.</summary>
    public ExplanationSource SourceOf(string explanation, string term)
    {
        if (FromDocument is not null) return ExplanationSource.Document;
        if (FromDictionary is { } entry && SharedWords(explanation, entry, term) >= 2) return ExplanationSource.Dictionary;
        return ExplanationSource.Model;
    }

    /// <summary>The meaningful words (5 letters and more) the two texts share, the term's left out.</summary>
    internal static int SharedWords(string a, string b, string term)
    {
        static HashSet<string> Words(string s) =>
            Regex.Split(Acronyms.Fold(s), @"[^\p{L}]+").Where(w => Graphemes.Count(w) >= 5).ToHashSet(StringComparer.Ordinal);
        var shared = Words(a);
        shared.IntersectWith(Words(b));
        shared.ExceptWith(Words(term));
        return shared.Count;
    }
}

/// <summary>Finds an acronym's long form in the text of the document (Acronyms.swift).</summary>
internal static class Acronyms
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);

    /// <summary>"BCE", "EBITDA", "PME", "COVID-19"…</summary>
    public static bool IsAcronym(string s)
    {
        var starts = Graphemes.Starts(s);
        if (starts.Count is < 2 or > 10 || s.Contains(' ')) return false;
        int letters = 0, upper = 0;
        for (var i = 0; i < starts.Count; i++)
        {
            var c = Graphemes.At(s, starts, i);
            if (!char.IsLetter(c[0]) && !(char.IsHighSurrogate(c[0]) && char.IsLetter(s, starts[i]))) continue;
            letters++;
            if (char.IsUpper(s, starts[i])) upper++;
        }
        return letters >= 2 && (double)upper / letters >= 0.6;
    }

    public static string? LongForm(string acronym, string text)
    {
        if (text.Length == 0) return null;
        var escaped = Regex.Escape(acronym);
        try
        {
            // "… Banque centrale européenne (BCE)"
            foreach (Match match in Regex.Matches(text, @"([^()\n.;:]{3,200})\(\s*" + escaped + @"\s*\)", RegexOptions.CultureInvariant, Timeout))
            {
                var words = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var keep = Math.Min(words.Length, Graphemes.Count(acronym) * 2 + 3);
                if (BestLongForm(acronym, string.Join(' ', words[^keep..])) is { } found) return found;
            }
            // "BCE (Banque centrale européenne)"
            foreach (Match match in Regex.Matches(text, @"\b" + escaped + @"\s*\(([^()]{3,150})\)", RegexOptions.CultureInvariant, Timeout))
            {
                var inside = match.Groups[1].Value;
                if (BestLongForm(acronym, inside) is not null) return inside.Trim(' ', '\t');
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }
        return null;
    }

    /// <summary>Schwartz and Hearst: each letter of the acronym is found, in order, in the long form, and the first one starts a word.</summary>
    public static string? BestLongForm(string shortForm, string longForm)
    {
        var original = Split(longForm);
        var folded = Split(Fold(longForm));
        if (folded.Count != original.Count) folded = Split(longForm.ToLowerInvariant());
        if (folded.Count != original.Count) return null;
        var letters = Split(Fold(shortForm)).Where(c => Graphemes.IsLetterOrDigit(c)).ToList();
        var s = letters.Count - 1;
        var l = folded.Count - 1;
        while (s >= 0)
        {
            while (l >= 0 && (folded[l] != letters[s] || (s == 0 && l > 0 && Graphemes.IsLetterOrDigit(folded[l - 1])))) l--;
            if (l < 0) return null;
            l--;
            s--;
        }
        var start = l + 1;
        while (start > 0 && !Graphemes.IsWhitespace(folded[start - 1])) start--;
        var result = TrimSpacesAndPunctuation(string.Concat(original.Skip(start)));
        var words = result.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return words >= 1 && words <= letters.Count * 2 + 3 ? result : null;
    }

    /// <summary>Case and accents left out, as Foundation's folding.</summary>
    internal static string Fold(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private static List<string> Split(string text)
    {
        var starts = Graphemes.Starts(text);
        var list = new List<string>(starts.Count);
        for (var i = 0; i < starts.Count; i++) list.Add(Graphemes.At(text, starts, i).ToString());
        return list;
    }

    private static string TrimSpacesAndPunctuation(string text)
    {
        static bool Trimmed(char c) => c == '\t' || char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator || char.IsPunctuation(c);
        int start = 0, end = text.Length;
        while (start < end && Trimmed(text[start])) start++;
        while (end > start && Trimmed(text[end - 1])) end--;
        return text[start..end];
    }
}
