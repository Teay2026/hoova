using Hoova.Core;
using Hoova.Gesture;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI.Core;

namespace Hoova.Views;

/// <summary>
/// The dialogs of the settings: the key and the model of a provider (askForKey on the Mac), the confirmation before a
/// download, and the recorder of a classic shortcut, which WinUI does not have. One at a time, as Windows wants.
/// </summary>
public sealed partial class SettingsView
{
    private bool _dialog;

    /// <summary>
    /// The model and the API key of a provider, checked by a very small request before they are kept (<see
    /// cref="ISettingsActions.UseRemote"/>). The dialog says what goes to the provider, and where the key stays.
    /// </summary>
    private async void AskForKey(Provider provider)
    {
        if (_actions is not { } actions)
        {
            return;
        }

        var model = new TextBox
        {
            Header = SettingsText.ModelField,
            PlaceholderText = provider.DefaultModel(),
            Text = _state.Remote == provider ? _state.RemoteModel ?? "" : "",
        };
        var key = new PasswordBox
        {
            Header = SettingsText.KeyField,
            PlaceholderText = _state.SavedKeys.Contains(provider) ? SettingsText.KeySaved : SettingsText.PasteHere,
        };
        var failure = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false, IsOpen = false };
        var fields = new StackPanel { Spacing = 12 };
        fields.Children.Add(new TextBlock { Text = SettingsText.ProviderNote(provider), TextWrapping = TextWrapping.Wrap });
        fields.Children.Add(model);
        if (!provider.IsLocal())
        {
            fields.Children.Add(key);
        }

        fields.Children.Add(failure);
        ContentDialog dialog = Dialog(SettingsText.UseProvider(provider), fields, SettingsText.Use);
        dialog.PrimaryButtonClick += async (sender, args) =>
        {
            ContentDialogButtonClickDeferral deferral = args.GetDeferral();
            sender.PrimaryButtonText = SettingsText.Checking(provider);
            sender.IsPrimaryButtonEnabled = false;
            failure.IsOpen = false;
            string? reason = await actions.UseRemote(provider, model.Text.Trim(), key.Password.Trim());
            sender.PrimaryButtonText = SettingsText.Use;
            sender.IsPrimaryButtonEnabled = true;
            if (reason is not null)
            {
                failure.Message = reason;
                failure.IsOpen = true;
                args.Cancel = true;
            }

            deferral.Complete();
        };

        // The key is what is typed first; for Ollama, which needs none, the model.
        dialog.Opened += (_, _) => (provider.IsLocal() ? (Control)model : key).Focus(FocusState.Programmatic);
        await Open(dialog);
    }

    /// <summary>Before a download: the name, the source and the size, then the click on « Télécharger » is the agreement.</summary>
    private async void ConfirmDownload(LocalModel model)
    {
        var note = new TextBlock { Text = SettingsText.DownloadNote(model), TextWrapping = TextWrapping.Wrap };
        ContentDialog dialog = Dialog(SettingsText.DownloadTitle(model), note, SettingsText.DownloadButton);
        if (await Open(dialog) == ContentDialogResult.Primary)
        {
            _actions?.UseLocal(model.Id);
        }
    }

    /// <summary>
    /// The recorder: the keys pressed together show as keycaps, with Ctrl, Alt or the Windows key, then « Enregistrer » asks
    /// the app, which says why it cannot (already taken). Escape, Tab and Enter alone keep their role in the dialog.
    /// </summary>
    private async void RecordShortcut()
    {
        Shortcut? recorded = _state.Shortcut;
        var keys = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            MinHeight = 30,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var failure = new InfoBar { Severity = InfoBarSeverity.Warning, IsClosable = false, IsOpen = false };
        var fields = new StackPanel { Spacing = 14 };
        fields.Children.Add(new TextBlock { Text = SettingsText.RecorderHint, TextWrapping = TextWrapping.Wrap });
        fields.Children.Add(new Border
        {
            Style = (Style)Resources["CardStyle"],
            Padding = new Thickness(12),
            MinHeight = 0,
            Child = keys,
        });
        fields.Children.Add(failure);

        void Show(ShortcutModifiers modifiers, ushort? key)
        {
            keys.Children.Clear();
            keys.Children.Add(Keycaps(ShortcutKeys.Names(modifiers, key)));
        }

        if (recorded is { } current)
        {
            Show(current.Modifiers, current.Key);
        }

        ContentDialog dialog = Dialog(SettingsText.ShortcutSection, fields, SettingsText.Use);
        dialog.IsPrimaryButtonEnabled = recorded is not null;
        dialog.PreviewKeyDown += (_, args) =>
        {
            VirtualKey key = args.Key;
            ShortcutModifiers modifiers = HeldModifiers();
            if (ShortcutKeys.Modifier(key) is { } modifier)
            {
                Show(modifiers | modifier, null);
                args.Handled = true;
                return;
            }

            if (modifiers == ShortcutModifiers.None && key is VirtualKey.Escape or VirtualKey.Tab or VirtualKey.Enter)
            {
                return;
            }

            if ((modifiers & (ShortcutModifiers.Control | ShortcutModifiers.Alt | ShortcutModifiers.Windows)) == 0)
            {
                failure.Message = SettingsText.RecorderHint;
                failure.IsOpen = true;
                args.Handled = true;
                return;
            }

            recorded = new Shortcut(modifiers, (ushort)key);
            Show(modifiers, (ushort)key);
            failure.IsOpen = false;
            dialog.IsPrimaryButtonEnabled = true;
            args.Handled = true;
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (recorded is not { } shortcut || _actions?.Shortcut(shortcut) is not { } reason)
            {
                return;
            }

            failure.Message = reason;
            failure.IsOpen = true;
            args.Cancel = true;
        };
        await Open(dialog);
    }

    private ContentDialog Dialog(string title, UIElement content, string primary) => new()
    {
        XamlRoot = XamlRoot,
        RequestedTheme = ActualTheme,
        Title = title,
        Content = content,
        PrimaryButtonText = primary,
        CloseButtonText = SettingsText.Cancel,
        DefaultButton = ContentDialogButton.Primary,
    };

    /// <summary>Shows a dialog, unless one is already open: Windows allows only one at a time.</summary>
    private async Task<ContentDialogResult> Open(ContentDialog dialog)
    {
        if (_dialog || XamlRoot is null)
        {
            return ContentDialogResult.None;
        }

        _dialog = true;
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            _dialog = false;
        }
    }

    private static ShortcutModifiers HeldModifiers()
    {
        static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
        ShortcutModifiers modifiers = ShortcutModifiers.None;
        if (Down(VirtualKey.Control))
        {
            modifiers |= ShortcutModifiers.Control;
        }

        if (Down(VirtualKey.Menu))
        {
            modifiers |= ShortcutModifiers.Alt;
        }

        if (Down(VirtualKey.Shift))
        {
            modifiers |= ShortcutModifiers.Shift;
        }

        if (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows))
        {
            modifiers |= ShortcutModifiers.Windows;
        }

        return modifiers;
    }
}
