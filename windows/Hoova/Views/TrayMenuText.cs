namespace Hoova.Views;

/// <summary>
/// The words of the menu of the icon: French, the source language, and its English, from the Mac's catalog where it has
/// them. Windows says « Paramètres » for settings, and puts a capital on the first word only, in English.
/// </summary>
internal static class TrayMenuText
{
    private static bool French => CardText.French;

    /// <summary>The reminder of the gesture, under the logo.</summary>
    public static string Reminder(string gesture) =>
        French ? $"Survole un mot, puis {gesture}" : $"Hover over a word, then tap {gesture}";

    public static string FinishSetup => French ? "Terminer l'installation…" : "Finish setup…";

    /// <summary>The line of the model when none is chosen.</summary>
    public static string Model => French ? "IA" : "AI";

    public static string LocalModel(string name) => French ? $"IA locale, {name}" : $"Local AI, {name}";

    public static string RemoteModel(string name) => French ? $"IA externe, {name}" : $"External AI, {name}";

    public static string Loading => French ? "Se charge…" : "Loading…";

    public static string Ready => French ? "Prête" : "Ready";

    public static string Missing => French ? "À choisir" : "Not set up";

    public static string Unavailable => French ? "Indisponible" : "Unavailable";

    public static string About => French ? "À propos de Hoova" : "About Hoova";

    public static string Settings => French ? "Paramètres…" : "Settings…";

    /// <summary>
    /// Windows only: where a wrong or inappropriate explanation is reported, as the Microsoft Store asks of an app that
    /// writes with a generative AI (policy 11.16).
    /// </summary>
    public static string ReportProblem => French ? "Signaler un problème…" : "Report a problem…";

    public static string Quit => French ? "Quitter Hoova" : "Quit Hoova";
}
