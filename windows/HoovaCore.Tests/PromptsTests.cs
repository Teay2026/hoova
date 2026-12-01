using Hoova.Core;

namespace HoovaCore.Tests;

/// <summary>
/// The prompt, read from Prompts.swift. These cases follow the Swift code line by line; shared/prompts.json, written on a
/// Mac from the Swift code itself, will be the contract once it exists.
/// </summary>
[TestClass]
public sealed class PromptsTests
{
    [TestMethod]
    public void InstructionsAreTheMacs()
    {
        Assert.StartsWith("You are Hoova. A reader points at a term they do not understand in a text. Explain to them,", Prompts.Instructions);
        Assert.EndsWith("even when the passage is in another language.", Prompts.Instructions);
        Assert.AreEqual(10, Prompts.Instructions.Split('\n').Length);
        Assert.DoesNotContain("\r", Prompts.Instructions);
    }

    [TestMethod]
    public void PromptGoesFromTheWidestToTheClosest()
    {
        var capture = new Capture("tribunal", "Le tribunal a jugé.") { Title = "Justice", Before = "Avant.", After = "Après." };
        var prompt = Prompts.Prompt(capture, Grounding.None, "fr", 3_000, "fr");
        Assert.AreEqual(
            "Page or document: \"Justice\"\nText just before the passage: \"Avant.\"\nText just after the passage: \"Après.\"\n"
            + "Passage: \"Le tribunal a jugé.\"\nTerm: \"tribunal\"\nThe passage is in French.\nAnswer in French.",
            prompt);
    }

    [TestMethod]
    public void NoTitleNoLanguageOfThePassage()
    {
        var prompt = Prompts.Prompt(new Capture("Agenda", "Agenda"), Grounding.None, "en", 3_000, null);
        Assert.AreEqual("Page or document: \"\"\nPassage: \"Agenda\"\nTerm: \"Agenda\"\nAnswer in English.", prompt);
    }

    [TestMethod]
    public void DefinitionsComeAfterTheTerm()
    {
        var prompt = Prompts.Prompt(new Capture("BCE", "La BCE monte ses taux."), new Grounding("BCE = Banque centrale européenne", "bce n."), "fr", 3_000, "fr");
        StringAssert.Contains(prompt, "Term: \"BCE\"\nDefinition given in the document: \"BCE = Banque centrale européenne\"\nDictionary definition: \"bce n.\"\nThe passage");
    }

    [TestMethod]
    public void TheBeginningOnlyComesFrom4000Characters()
    {
        var capture = new Capture("taux", "Le taux monte.") { Beginning = "Début.", Before = "Avant.", After = "Après." };
        Assert.IsNull(Prompts.Surroundings(capture, 3_999).Beginning);
        Assert.AreEqual("Début.", Prompts.Surroundings(capture, 4_000).Beginning);
        Assert.AreEqual((null, null, null), Prompts.Surroundings(capture, 0));
    }

    [TestMethod]
    public void SmallBudgetCutsAtWords()
    {
        const string text = "one two three four five six seven eight nine ten eleven twelve";
        var (_, before, after) = Prompts.Surroundings(new Capture("x", "x") { Before = text, After = text }, 40);
        // A quarter for the text after (10), the rest for the text before (30).
        Assert.AreEqual("one two…", after);
        Assert.AreEqual("…eight nine ten eleven twelve", before);
    }

    [TestMethod]
    public void TheShareLeftGoesToTheTextAfter()
    {
        const string text = "one two three four five six seven eight nine ten eleven twelve";
        var (_, before, after) = Prompts.Surroundings(new Capture("x", "x") { Before = "Here:", After = text }, 40);
        // The text before takes 5 of its 30: the text after gets 10 + 25 = 35.
        Assert.AreEqual("Here:", before);
        Assert.AreEqual("one two three four five six seven…", after);
    }

    [TestMethod]
    public void CharactersAreCountedAsPeopleSeeThem()
    {
        // A family emoji is 11 UTF-16 units but one character: 6 characters fit in a head of 6.
        const string family = "👨‍👩‍👧‍👦";
        Assert.AreEqual("a " + family + " b", Prompts.Head("a " + family + " b", 5));
        Assert.AreEqual("a " + family + "…", Prompts.Head("a " + family + " b c", 5));
        Assert.AreEqual("…ab", Prompts.Tail("x\r\nab", 3));
    }

    [TestMethod]
    public void CutWithoutWhitespaceKeepsTheWholeCut()
    {
        Assert.AreEqual("abcd…", Prompts.Head("abcdefgh", 4));
        Assert.AreEqual("…efgh", Prompts.Tail("abcdefgh", 4));
        Assert.AreEqual("…", Prompts.Head(" abcdefgh", 4));
    }

    [TestMethod]
    [DataRow("Le noyau de l'atome.", "Le noyau de l'atome.", false)]
    [DataRow("[?] Peut-être une mesure.", "Peut-être une mesure.", true)]
    [DataRow("Pas sûr : un terme de droit.", "un terme de droit.", true)]
    [DataRow("PAS SÛR : en majuscules.", "en majuscules.", true)]
    [DataRow("pas sur: sans accent.", "sans accent.", true)]
    [DataRow("**Gras** au milieu.", "Gras au milieu.", false)]
    [DataRow("[", "", false)]
    [DataRow("Pas s", "", false)]
    [DataRow("Pas mal du tout.", "Pas mal du tout.", false)]
    [DataRow("[?]\nRetour à la ligne.", "\nRetour à la ligne.", true)]
    public void SplitSeparatesTheDoubt(string raw, string text, bool uncertain) =>
        Assert.AreEqual((text, uncertain), Prompts.Split(raw));

    [TestMethod]
    public void SplitComparesUpToCanonicalEquivalence() =>
        Assert.AreEqual(("accent décomposé.", true), Prompts.Split("Pas sûr : accent décomposé."));

    [TestMethod]
    public void GemmaFormatLeavesTheBosToTheServer()
    {
        var text = GemmaFormat.Text("Rules.", "Prompt.");
        Assert.AreEqual("<|turn>system\nRules.<turn|>\n<|turn>user\nPrompt.<turn|>\n<|turn>model\n", text);
    }

    [TestMethod]
    public void AcronymLongFormIsFoundInTheDocument()
    {
        var grounding = Grounding.Find(new Capture("BCE", "La BCE a relevé ses taux.") { DocumentText = "La Banque centrale européenne (BCE) décide." });
        Assert.AreEqual("BCE = Banque centrale européenne", grounding.FromDocument);
        Assert.IsNull(Grounding.Find(new Capture("tribunal", "Le tribunal.")).FromDocument);
    }

    [TestMethod]
    public void LanguageIsTheContextsNotTheTerms()
    {
        var language = new ExplanationLanguage(new SimpleLanguageRecognizer(), systemLanguage: () => "en");
        var capture = new Capture("garbage collector", "The garbage collector frees memory that is no longer used.")
        {
            Before = "Dans ce chapitre, on voit comment Java gère la mémoire de vos programmes.\nVoici la définition donnée par la documentation officielle :",
            After = "Autrement dit, vous n'avez pas à libérer la mémoire vous-même, contrairement au C.",
        };
        Assert.AreEqual("fr", language.Code(capture));
        Assert.AreEqual("en", language.Passage(capture));
        Assert.AreEqual("en", language.Code(new Capture("Deadline", "Deadline")));
    }
}
