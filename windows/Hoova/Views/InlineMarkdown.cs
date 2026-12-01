namespace Hoova.Views;

/// <summary>A piece of the explanation, and how the model styled it.</summary>
internal readonly record struct StyledText(string Text, bool Bold, bool Italic);

/// <summary>
/// The model sometimes puts a word in *italic* or **bold**, in Markdown: the card shows it so, instead of the asterisks,
/// as AttributedString(markdown:) does on the Mac, inline only. A marker without its closing one stays as it is.
/// </summary>
internal static class InlineMarkdown
{
    public static List<StyledText> Parse(string text)
    {
        var pieces = new List<StyledText>();
        int plain = 0;
        int i = 0;
        while (i < text.Length)
        {
            string? marker = text[i] switch
            {
                '*' when i + 1 < text.Length && text[i + 1] == '*' => "**",
                '*' => "*",
                '_' => "_",
                _ => null,
            };
            if (marker is not null && Closing(text, i, marker) is int close)
            {
                if (i > plain)
                {
                    pieces.Add(new StyledText(text[plain..i], false, false));
                }

                bool bold = marker == "**";
                pieces.Add(new StyledText(text[(i + marker.Length)..close], bold, !bold));
                i = close + marker.Length;
                plain = i;
                continue;
            }

            i++;
        }

        if (plain < text.Length)
        {
            pieces.Add(new StyledText(text[plain..], false, false));
        }

        return pieces;
    }

    /// <summary>
    /// Where a styled span that opens at <paramref name="start"/> closes: in the same paragraph, with some text inside that
    /// neither starts nor ends with a space. An underscore inside a word (snake_case) opens nothing.
    /// </summary>
    private static int? Closing(string text, int start, string marker)
    {
        int from = start + marker.Length;
        if (from >= text.Length || char.IsWhiteSpace(text[from]))
        {
            return null;
        }

        if (marker == "_" && start > 0 && char.IsLetterOrDigit(text[start - 1]))
        {
            return null;
        }

        for (int close = text.IndexOf(marker, from + 1, StringComparison.Ordinal); close >= 0;
            close = text.IndexOf(marker, close + 1, StringComparison.Ordinal))
        {
            if (text.AsSpan(from, close - from).Contains('\n'))
            {
                return null;
            }

            if (!char.IsWhiteSpace(text[close - 1]))
            {
                return close;
            }
        }

        return null;
    }
}
