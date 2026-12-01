using System.Globalization;
using Hoova.Core;
using Hoova.Gesture;
using Windows.Foundation.Collections;
using Windows.Security.Credentials;
using Windows.Storage;

namespace Hoova.Settings;

/// <summary>
/// The settings of the app, kept in the package's local settings (Preferences.swift on the Mac). The API keys stay in the
/// Credential Manager of Windows, never in a file nor a log. Interface thread.
/// </summary>
internal static class Preferences
{
    /// <summary>The resource of Hoova's keys in the Credential Manager; each key is under its provider's identifier.</summary>
    private const string KeyResource = "Hoova";

    private static IPropertySet Values => ApplicationData.Current.LocalSettings.Values;

    public static TriggerKey TriggerKey
    {
        get => Enum.TryParse(Values["triggerKey"] as string, out TriggerKey key) ? key : TriggerKey.Control;
        set => Values["triggerKey"] = value.ToString();
    }

    /// <summary>The classic shortcut, besides the double tap: none by default, as on the Mac.</summary>
    public static Shortcut? Shortcut
    {
        get => Values["shortcut"] is string text && text.Split(':') is [var modifiers, var key]
            && int.TryParse(modifiers, CultureInfo.InvariantCulture, out int mods)
            && ushort.TryParse(key, CultureInfo.InvariantCulture, out ushort code)
                ? new Shortcut((ShortcutModifiers)mods, code)
                : null;
        set => Values["shortcut"] = value is { } shortcut
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)shortcut.Modifiers}:{shortcut.Key}")
            : null;
    }

    /// <summary>The language of the explanations: the text's, by default, or a language chosen.</summary>
    public static string Language
    {
        get => Values["language"] as string ?? ExplanationLanguage.TextSetting;
        set => Values["language"] = value;
    }

    /// <summary>The step of the welcome window; <see cref="Setup.SetupStep.Done"/> once it is over.</summary>
    public static Setup.SetupStep SetupStep
    {
        get => Enum.TryParse(Values["setupStep"] as string, out Setup.SetupStep step) ? step : Setup.SetupStep.Welcome;
        set => Values["setupStep"] = value.ToString();
    }

    /// <summary>A model was chosen, of Hoova's or a provider's: until then, the welcome shows none as chosen.</summary>
    public static bool ModelChosen => Values["local"] is string || Values["provider"] is string;

    /// <summary>The model of Hoova chosen (<see cref="LocalModel.Id"/>); its default is the fastest on this PC.</summary>
    public static LocalModel LocalModel
    {
        get => LocalModel.FromId(Values["local"] as string) ?? LocalModel.Default;
        set => Values["local"] = value.Id;
    }

    /// <summary>The external provider in use; null when Hoova's own model is used, the default.</summary>
    public static Provider? Provider
    {
        get => Providers.FromId(Values["provider"] as string);
        set => Values["provider"] = value?.Id();
    }

    /// <summary>The model chosen at a provider; null for its default.</summary>
    public static string? RemoteModel(Provider provider) => Values[$"model.{provider.Id()}"] as string;

    public static void SetRemoteModel(Provider provider, string model) => Values[$"model.{provider.Id()}"] = model;

    /// <summary>The API key kept for a provider, or null.</summary>
    public static string? Key(Provider provider)
    {
        try
        {
            PasswordCredential credential = new PasswordVault().Retrieve(KeyResource, provider.Id());
            credential.RetrievePassword();
            return credential.Password;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null; // none kept
        }
    }

    /// <summary>Keeps a provider's API key in the Credential Manager, in place of the one before.</summary>
    public static void SetKey(Provider provider, string key)
    {
        var vault = new PasswordVault();
        try
        {
            vault.Remove(vault.Retrieve(KeyResource, provider.Id()));
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // None kept before.
        }

        vault.Add(new PasswordCredential(KeyResource, provider.Id(), key));
    }

    /// <summary>The providers whose key is kept.</summary>
    public static IReadOnlySet<Provider> SavedKeys()
    {
        var saved = new HashSet<Provider>();
        try
        {
            foreach (PasswordCredential credential in new PasswordVault().FindAllByResource(KeyResource))
            {
                if (Providers.FromId(credential.UserName) is { } provider)
                {
                    saved.Add(provider);
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // None kept.
        }

        return saved;
    }
}
