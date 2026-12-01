using System.Globalization;
using System.Text;

namespace Hoova.Core;

/// <summary>
/// The instructions given to the model, and the prompt for each term (Prompts.swift on the Mac). The bench is the contract
/// between the two versions: given the same inputs, both write the same prompt, byte for byte (shared/prompts.json).
/// </summary>
public static class Prompts
{
    /// <summary>
    /// The instructions, exactly as on the Mac. Short: less to read is faster and more accurate. In English, for every
    /// language: the language of the answer is asked at the end of the prompt. Built with "\n" so that the line endings
    /// of this file never change them.
    /// </summary>
    public static readonly string Instructions =
        "You are Hoova. A reader points at a term they do not understand in a text. "
        + "Explain to them, in simple words, what the term means in this passage.\n"
        + "Rules:\n"
        + "- One or two short sentences, 45 words at most.\n"
        + "- Give the meaning of the term in this passage, not all its meanings.\n"
        + "- Read the passage first: when its own words show the meaning, use that meaning. Only when the passage allows "
        + "several meanings, let the title, the beginning of the document and the text around it decide.\n"
        + "- If the term is part of an expression (for example \"interest rate\"), explain the whole expression.\n"
        + "- If a reference definition is given and fits the passage, rely on it.\n"
        + "- Do not make anything up. If you are not sure, start with \"[?]\".\n"
        + "- No introduction, do not copy the passage, no formatting.\n"
        + "- Write in the language asked at the end, even when the passage is in another language.";

    /// <summary>Below this budget, the beginning of the document is left out: it is for an external model's budget.</summary>
    public const int BeginningFromBudget = 4_000;

    /// <summary>Who gets the share a text leaves: the text after, then the beginning.</summary>
    private static readonly int[] SpareOrder = [2, 0];

    /// <summary>
    /// The prompt for a term. From the widest to the closest: the subject, then the passage, just before the term. The
    /// model leans on what it reads last.
    /// </summary>
    /// <param name="answerLanguage">The code of the answer's language (<see cref="ExplanationLanguage.Code"/>).</param>
    /// <param name="budget">What is sent at most of the text around the passage, in characters.</param>
    /// <param name="passageLanguage">The language of the passage itself, when it is recognized.</param>
    public static string Prompt(Capture capture, Grounding grounding, string answerLanguage, int budget, string? passageLanguage)
    {
        var prompt = new StringBuilder(Probe(capture.Title ?? "")).Append('"');
        var (beginning, before, after) = Surroundings(capture, budget);
        if (beginning is not null) prompt.Append("\nBeginning of the document: \"").Append(beginning).Append('"');
        if (before is not null) prompt.Append("\nText just before the passage: \"").Append(before).Append('"');
        if (after is not null) prompt.Append("\nText just after the passage: \"").Append(after).Append('"');
        prompt.Append("\nPassage: \"").Append(capture.Context).Append('"');
        prompt.Append("\nTerm: \"").Append(capture.Term).Append('"');
        if (grounding.FromDocument is { } definition) prompt.Append("\nDefinition given in the document: \"").Append(definition).Append('"');
        if (grounding.FromDictionary is { } entry) prompt.Append("\nDictionary definition: \"").Append(entry).Append('"');
        // The languages in the prompt rather than in the instructions: their cache serves every language. The passage's
        // helps read the term as a word of that language; the answer's comes last, just before the model writes.
        if (passageLanguage is not null) prompt.Append("\nThe passage is in ").Append(ExplanationLanguage.Name(passageLanguage)).Append('.');
        prompt.Append("\nAnswer in ").Append(ExplanationLanguage.Name(answerLanguage)).Append('.');
        return prompt.ToString();
    }

    /// <summary>
    /// The text around the passage, cut to <paramref name="budget"/> characters. The beginning of the document and the text
    /// after get a quarter each at most, the text before the rest; the share a text does not take goes to the others, the
    /// text after first. The text before keeps what touches the passage, the two others what comes first.
    /// </summary>
    public static (string? Beginning, string? Before, string? After) Surroundings(Capture capture, int budget)
    {
        if (budget <= 0) return (null, null, null);
        // Only with a large budget, an external model's: at the bench, Gemma 4 E4B followed the beginning when it used the
        // term in another sense.
        var beginning = budget >= BeginningFromBudget ? capture.Beginning : null;
        int[] lengths = [Graphemes.Count(beginning), Graphemes.Count(capture.Before), Graphemes.Count(capture.After)];
        int[] shares = [Math.Min(lengths[0], budget / 4), 0, Math.Min(lengths[2], budget / 4)];
        shares[1] = Math.Min(lengths[1], budget - shares[0] - shares[2]);
        var spare = budget - shares[0] - shares[1] - shares[2];
        foreach (var index in SpareOrder)
        {
            if (spare <= 0) continue;
            var more = Math.Min(lengths[index] - shares[index], spare);
            shares[index] += more;
            spare -= more;
        }
        return (Head(beginning, shares[0]), Tail(capture.Before, shares[1]), Head(capture.After, shares[2]));
    }

    /// <summary>The first <paramref name="count"/> characters, cut at the end of a word.</summary>
    internal static string? Head(string? text, int count)
    {
        if (text is null || count <= 0) return null;
        var starts = Graphemes.Starts(text);
        if (starts.Count <= count) return text;
        for (var index = count - 1; index >= 0; index--)
        {
            if (Graphemes.IsWhitespace(Graphemes.At(text, starts, index))) return text[..starts[index]] + "…";
        }
        return text[..starts[count]] + "…";
    }

    /// <summary>The last <paramref name="count"/> characters, cut at the start of a word.</summary>
    internal static string? Tail(string? text, int count)
    {
        if (text is null || count <= 0) return null;
        var starts = Graphemes.Starts(text);
        if (starts.Count <= count) return text;
        var first = starts.Count - count;
        for (var index = first; index < starts.Count; index++)
        {
            if (!Graphemes.IsWhitespace(Graphemes.At(text, starts, index))) continue;
            var next = index + 1 < starts.Count ? starts[index + 1] : text.Length;
            return "…" + text[next..];
        }
        return "…" + text[starts[first]..];
    }

    /// <summary>The start of every prompt, up to the title. Everything before it is common, and stays in the cache.</summary>
    public static string Probe(string title) => "Page or document: \"" + title;

    private static readonly string[] Unsure = ["[?]", "pas sûr :", "pas sûr:", "pas sur :", "pas sur:"];

    /// <summary>
    /// Separates the mention of doubt ("[?]" or "Pas sûr :") from the text, and removes stray formatting. While the answer
    /// is being written, "[" or "Pas s…" may be the start of the mention: nothing is shown until it is clear.
    /// </summary>
    public static (string Text, bool Uncertain) Split(string raw)
    {
        var text = raw.Trim().Replace("**", "", StringComparison.Ordinal);
        // Swift compares strings up to canonical equivalence: "u" and a combining circumflex equal "û".
        var lowered = Composed(text.ToLowerInvariant());
        if (lowered.Length > 0
            && Array.Exists(Unsure, marker => marker.StartsWith(lowered, StringComparison.Ordinal) && marker != lowered))
            return ("", false);
        var found = Array.Find(Unsure, marker => lowered.StartsWith(marker, StringComparison.Ordinal));
        if (found is null) return (text, false);
        return (TrimSpaces(Graphemes.DropFirst(text, Graphemes.Count(found))), true);
    }

    private static string Composed(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    /// <summary>Removes spaces and tabs at both ends, but not line breaks (Foundation's <c>.whitespaces</c>).</summary>
    private static string TrimSpaces(string text)
    {
        static bool IsSpace(char c) => c == '\t' || char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;
        var start = 0;
        var end = text.Length;
        while (start < end && IsSpace(text[start])) start++;
        while (end > start && IsSpace(text[end - 1])) end--;
        return text[start..end];
    }
}

/// <summary>The prompt in Gemma 4's chat format, as the Mac's tokenizer writes it (chat_template.jinja).</summary>
public static class GemmaFormat
{
    /// <summary>
    /// The instructions as the system turn, the prompt as the user turn, then the start of the model's turn. Without the
    /// BOS token: llama-server adds it itself (the GGUF says add_bos_token), and a second one would change the tokens.
    /// </summary>
    public static string Text(string instructions, string prompt) =>
        "<|turn>system\n" + instructions.Trim() + "<turn|>\n<|turn>user\n" + prompt.Trim() + "<turn|>\n<|turn>model\n";
}
