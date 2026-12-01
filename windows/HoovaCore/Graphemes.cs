using System.Buffers;
using System.Globalization;
using System.Text;

namespace Hoova.Core;

/// <summary>
/// Counts and cuts text as Swift does on the Mac: in characters as people see them (grapheme clusters), never in UTF-16
/// units. An emoji or an accent written as two code points is one character, so a cut never splits it, and the prompt
/// stays the Mac's.
/// </summary>
internal static class Graphemes
{
    public static int Count(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var count = 0;
        for (var span = text.AsSpan(); !span.IsEmpty; span = span[StringInfo.GetNextTextElementLength(span)..]) count++;
        return count;
    }

    /// <summary>Where each character starts, in UTF-16 units.</summary>
    public static List<int> Starts(string text)
    {
        var starts = new List<int>(text.Length);
        for (var offset = 0; offset < text.Length; offset += StringInfo.GetNextTextElementLength(text.AsSpan(offset)))
            starts.Add(offset);
        return starts;
    }

    /// <summary>The character at <paramref name="index"/> of <paramref name="starts"/>.</summary>
    public static ReadOnlySpan<char> At(string text, List<int> starts, int index)
    {
        var end = index + 1 < starts.Count ? starts[index + 1] : text.Length;
        return text.AsSpan(starts[index], end - starts[index]);
    }

    /// <summary>Whether a character is whitespace, as Swift's <c>Character.isWhitespace</c>: by its first code point.</summary>
    public static bool IsWhitespace(ReadOnlySpan<char> character) =>
        Rune.DecodeFromUtf16(character, out var rune, out _) == OperationStatus.Done && Rune.IsWhiteSpace(rune);

    /// <summary>Whether a character is a letter or a digit, by its first code point.</summary>
    public static bool IsLetterOrDigit(ReadOnlySpan<char> character) =>
        Rune.DecodeFromUtf16(character, out var rune, out _) == OperationStatus.Done && Rune.IsLetterOrDigit(rune);

    /// <summary>The first <paramref name="count"/> characters.</summary>
    public static string Prefix(string text, int count)
    {
        if (count <= 0) return "";
        var starts = Starts(text);
        return count >= starts.Count ? text : text[..starts[count]];
    }

    /// <summary>The last <paramref name="count"/> characters.</summary>
    public static string Suffix(string text, int count)
    {
        if (count <= 0) return "";
        var starts = Starts(text);
        return count >= starts.Count ? text : text[starts[starts.Count - count]..];
    }

    /// <summary>The text without its first <paramref name="count"/> characters.</summary>
    public static string DropFirst(string text, int count)
    {
        if (count <= 0) return text;
        var starts = Starts(text);
        return count >= starts.Count ? "" : text[starts[count]..];
    }
}
