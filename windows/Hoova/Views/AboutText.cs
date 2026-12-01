namespace Hoova.Views;

/// <summary>
/// The words of « À propos de Hoova »: the Mac's credits (Resources/Credits/en.html and fr.html), French and English as
/// they are, with what Hoova is built with on Windows instead of the Mac's libraries. The texts the Mac has no
/// equivalent for are marked « Windows only ».
/// </summary>
internal static class AboutText
{
    private static bool French => CardText.French;

    /// <summary>A space that never breaks a line: the end of a long name stays together.</summary>
    private static readonly string Nbsp = ((char)0xA0).ToString();

    /// <summary>The title of the window, as the line of the Mac's menu.</summary>
    public static string Title => French ? "À propos de Hoova" : "About Hoova";

    public static string Version(string version) => $"Version {version}";

    public static string OpenSource => French ? "Hoova est open source, sous licence MIT." : "Hoova is open source, under the MIT license.";

    public static string NotUnderLicense => French
        ? "Le nom, le logo, la mascotte et l’icône de Hoova ne sont pas sous cette licence."
        : "Hoova’s name, logo, mascot and icon are not under this license.";

    /// <summary>After « Gemma 4 », in bold.</summary>
    public static string Gemma => French ? ", de Google, sous licence Apache 2.0." : ", by Google, under the Apache 2.0 license.";

    public static string BuiltWith => French ? "Fait avec" : "Built with";

    /// <summary>
    /// Windows only: what Hoova for Windows is built with, each with its license, read in its package (28 November): the
    /// Windows App SDK is under Microsoft's own terms, not MIT.
    /// </summary>
    public static string[] Components => French
        ?
        [
            "llama.cpp, des auteurs de ggml (MIT)",
            "OpenMP, du projet LLVM (Apache 2.0 avec les exceptions LLVM)",
            "Windows App SDK, de Microsoft (termes du contrat de licence logiciel" + Nbsp + "Microsoft)",
            "WebView2, de Microsoft (BSD à 3" + Nbsp + "clauses)",
            ".NET et CsWin32, de Microsoft (MIT)",
            "Nunito, des auteurs du projet Nunito (SIL Open Font License 1.1)",
        ]
        :
        [
            "llama.cpp, by the ggml authors (MIT)",
            "OpenMP, by the LLVM Project (Apache 2.0 with LLVM exceptions)",
            "Windows App SDK, by Microsoft (Microsoft Software License Terms)",
            "WebView2, by Microsoft (BSD 3-Clause)",
            ".NET and CsWin32, by Microsoft (MIT)",
            "Nunito, by the Nunito Project Authors (SIL Open Font License 1.1)",
        ];

    /// <summary>The Mac's « Their full licenses are inside the app: Hoova › Contents › Resources › Licenses. », without the Mac's path.</summary>
    public static string Licenses => French ? "Leurs licences complètes sont dans l’app." : "Their full licenses are inside the app.";

    /// <summary>Windows only: the link that opens them.</summary>
    public static string ViewLicenses => French ? "Voir les licences" : "View licenses";

    /// <summary>Windows only, for now: what an explanation is not (the legal review of 1 December 2026).</summary>
    public static string AiDisclaimer => French
        ? "Les explications de Hoova sont écrites par une IA et peuvent être fausses. Elles ne sont pas un avis médical, juridique ou financier."
        : "Hoova’s explanations are written by AI and can be wrong. They are not medical, legal or financial advice.";
}
