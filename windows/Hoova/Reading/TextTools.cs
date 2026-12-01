using System.Globalization;
using System.Text;

namespace Hoova.Reading;

/// <summary>
/// Small text helpers for reading. Temporary: the core session ports the Mac's TextAround (word, paragraph,
/// sentences), and the app will use that one.
/// </summary>
internal static class TextTools
{
    /// <summary>Whitespace runs, line breaks included, become one space.</summary>
    public static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || c == ' ')
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>A word without the spaces and punctuation that may come around it.</summary>
    public static string CleanWord(string text)
    {
        string word = Clean(text);
        int start = 0, end = word.Length;
        while (start < end && !char.IsLetterOrDigit(word[start]) && word[start] != '_')
        {
            start++;
        }

        while (end > start && !char.IsLetterOrDigit(word[end - 1]) && word[end - 1] != '_')
        {
            end--;
        }

        return word[start..end];
    }

    /// <summary>
    /// A selection without the whitespace, and without the sentence punctuation around a single word: Acrobat selects
    /// « matin, » with its comma (29 November). A trailing period goes only when it is the word's only one (« U.S. »
    /// keeps its own). A selection of several words stays whole.
    /// </summary>
    public static string CleanSelection(string text)
    {
        const string Around = ",;:!?«»\"“”‘’()[]{}";
        string selection = Clean(text);
        if (selection.Contains(' '))
        {
            return selection;
        }

        int start = 0, end = selection.Length;
        while (start < end && Around.Contains(selection[start]))
        {
            start++;
        }

        while (end > start
            && (Around.Contains(selection[end - 1]) || (selection[end - 1] == '.' && selection.IndexOf('.', start) == end - 1)))
        {
            end--;
        }

        return start < end ? selection[start..end] : selection;
    }

    /// <summary>At most <paramref name="maxLength"/> characters of a paragraph, centered on the term.</summary>
    public static string Window(string paragraph, string term, int maxLength)
    {
        if (paragraph.Length <= maxLength)
        {
            return paragraph;
        }

        int index = paragraph.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return paragraph[..maxLength];
        }

        int start = Math.Clamp(index + (term.Length / 2) - (maxLength / 2), 0, paragraph.Length - maxLength);
        return paragraph.Substring(start, maxLength);
    }

    /// <summary>Lowercase, without accents nor repeated spaces: texts read in different ways compare so.</summary>
    public static string Fold(string text)
    {
        string decomposed = Clean(text).ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The beginning of a term, in the form that finds it again in a text read another way.</summary>
    public static string Needle(string term) => Fold(term.Length > 25 ? term[..25] : term);

    /// <summary>A trimmed text, or null when nothing is left.</summary>
    public static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
