using System.Diagnostics;
using System.Globalization;
using Hoova.Core;
using Hoova.Gesture;
using Hoova.Settings;
using Hoova.Tray;
using Hoova.Views;
using Windows.ApplicationModel;
using Windows.Storage;

namespace Hoova;

/// <summary>
/// The settings, as AppDelegate.swift handles them on the Mac: the key of the gesture, the classic shortcut, the
/// language, the startup, and the model, of Hoova or of a provider. Each counts at once, without relaunching.
/// Interface thread.
/// </summary>
public partial class App
{
    private const string StartupTaskId = "HoovaStartup";

    /// <summary>Downloads go through their own client: a model is several GB, and takes its time.</summary>
    private static readonly HttpClient s_downloads = new() { Timeout = Timeout.InfiniteTimeSpan };

    private ExplanationLanguage _language = new(new SimpleLanguageRecognizer());
    private string _languageSetting = ExplanationLanguage.TextSetting;
    private int _shortcutKey;
    private SettingsWindow? _settings;
    private StartupState _startup;
    private IReadOnlySet<Provider> _savedKeys = new HashSet<Provider>();
    private CancellationTokenSource? _download;
    private string? _preparing;
    private double _progress;
    private string? _downloadFailure;

    /// <summary>The model of Hoova asked for last: « Réessayer » asks for it again.</summary>
    private LocalModel? _asked;

    /// <summary>The engine chosen last time: a provider's when its key is kept, otherwise Hoova's own model.</summary>
    private IEngine StartingEngine()
    {
        if (Preferences.Provider is { } provider
            && (provider.IsLocal() ? "" : Preferences.Key(provider)) is { } key)
        {
            return Engines.CreateRemote(provider, Preferences.RemoteModel(provider), key, _language);
        }

        return Engines.CreateLocal(Preferences.LocalModel, _language, line => Debug.WriteLine($"llama-server: {line}"));
    }

    /// <summary>Uses another engine: the one before stops, and frees its memory. Then the new one prepares.</summary>
    private void UseEngine(IEngine engine)
    {
        _explaining?.Cancel();
        IEngine old = _engine;
        old.LoadedChanged -= OnLoadedChanged;
        engine.LoadedChanged += OnLoadedChanged;
        _engine = engine;
        Volatile.Write(ref _modelLoaded, false);
        if (_tray is { } tray)
        {
            tray.Asleep = false;
        }

        if (old is not NoEngine)
        {
            _ = old.DisposeAsync().AsTask();
        }
    }

    /// <summary>The gesture as the card and the menu say it: the classic shortcut if there is one, else the key twice.</summary>
    private static string GestureLabel()
    {
        if (Preferences.Shortcut is { } shortcut)
        {
            return ShortcutText(shortcut);
        }

        string key = Preferences.TriggerKey == TriggerKey.Shift ? (CardText.French ? "Maj" : "Shift") : "Ctrl";
        return $"{key} {key}";
    }

    private static string ShortcutText(Shortcut shortcut)
    {
        var parts = new List<string>();
        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Shift))
        {
            parts.Add(CardText.French ? "Maj" : "Shift");
        }

        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(shortcut.Key switch
        {
            >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)shortcut.Key).ToString(),
            >= 0x70 and <= 0x87 => string.Create(CultureInfo.InvariantCulture, $"F{shortcut.Key - 0x6F}"),
            0x20 => CardText.French ? "Espace" : "Space",
            _ => string.Create(CultureInfo.InvariantCulture, $"0x{shortcut.Key:X2}"),
        });
        return string.Join('+', parts);
    }

    /// <summary>« Paramètres… » in the menu: the window, in front, with the settings as they are now.</summary>
    private async Task OpenSettingsAsync()
    {
        _settings ??= new SettingsWindow();
        _savedKeys = Preferences.SavedKeys();
        await RefreshStartupAsync();
        _settings.Show(CurrentSettings(), new SettingsActions(this));
    }

    /// <summary>A setting changed, or a download moved: the open windows, the settings and the welcome, show it.</summary>
    private void RefreshWindows()
    {
        _settings?.Update(CurrentSettings());
        _setup?.Update(CurrentSetup());
    }

    private SettingsState CurrentSettings()
    {
        Provider? remote = _engine is RemoteEngine ? Preferences.Provider : null;
        return new SettingsState
        {
            TriggerKey = Preferences.TriggerKey,
            Shortcut = Preferences.Shortcut,
            Language = _languageSetting,
            Startup = _startup,
            Local = _engine is LlamaServerEngine ? Preferences.LocalModel.Id : null,
            Remote = remote,
            RemoteModel = remote is { } provider ? Preferences.RemoteModel(provider) ?? provider.DefaultModel() : null,
            SavedKeys = _savedKeys,
            Sizes = LocalModel.All.Where(model => Engines.ModelPath(model) is not null).ToDictionary(model => model.Id, model => model.Size),
            Preparing = _preparing,
            Progress = _progress,
            Failure = _downloadFailure,
        };
    }

    private async Task RefreshStartupAsync()
    {
        try
        {
            StartupTask task = await StartupTask.GetAsync(StartupTaskId);
            _startup = task.State switch
            {
                StartupTaskState.Enabled => StartupState.On,
                StartupTaskState.DisabledByUser => StartupState.OffInWindows,
                StartupTaskState.DisabledByPolicy or StartupTaskState.EnabledByPolicy => StartupState.ByPolicy,
                _ => StartupState.Off,
            };
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Startup task: {e.GetType().Name}");
        }
    }

    private async Task SetStartupAsync(bool on)
    {
        try
        {
            StartupTask task = await StartupTask.GetAsync(StartupTaskId);
            if (on)
            {
                await task.RequestEnableAsync();
            }
            else
            {
                task.Disable();
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Startup task: {e.GetType().Name}");
        }

        await RefreshStartupAsync();
        RefreshWindows();
    }

    /// <summary>A model of Hoova: used at once when it is on this PC, downloaded first otherwise.</summary>
    private void UseLocal(LocalModel model)
    {
        if (Engines.ModelPath(model) is null)
        {
            _ = DownloadAsync(model);
            return;
        }

        _download?.Cancel();
        Preferences.LocalModel = model;
        Preferences.Provider = null;
        UseEngine(Engines.CreateLocal(model, _language, line => Debug.WriteLine($"llama-server: {line}")));
        _ = PrepareAsync();
        RefreshWindows();
    }

    /// <summary>
    /// Downloads a model of Hoova, resuming where a download stopped; the icon's little moon fills meanwhile. Once
    /// complete and checked, the model is used.
    /// </summary>
    private async Task DownloadAsync(LocalModel model)
    {
        _download?.Cancel();
        var download = new CancellationTokenSource();
        _download = download;
        _preparing = model.Id;
        _asked = model;
        _progress = ModelDownload.Downloaded(model, Engines.ModelFolder) / (double)model.Size;
        _downloadFailure = null;
        Preparing(_progress);
        int shown = -1;
        var progress = new Progress<double>(value =>
        {
            _progress = value;
            if ((int)(value * 100) != shown && _download == download)
            {
                shown = (int)(value * 100); // each percent, not each piece received
                Preparing(value);
            }
        });
        try
        {
            await ModelDownload.DownloadAsync(model, Engines.ModelFolder, s_downloads, progress, download.Token);
            if (_download == download)
            {
                _preparing = null;
                Preparing(null);
                UseLocal(model);
            }
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested)
        {
            // Another choice, or Hoova quits: the part received stays, and resumes next time.
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Download: {(e as EngineException)?.Error.ToString() ?? e.GetType().Name}");
            _downloadFailure = (e is EngineException failure ? AppText.Failure(failure) : null) ?? AppText.DownloadStopped;
        }
        finally
        {
            if (_download == download)
            {
                _preparing = null;
                Preparing(null);
            }
        }
    }

    /// <summary>A download moved: the window shows it, and the icon's moon fills.</summary>
    private void Preparing(double? progress)
    {
        if (_tray is { } tray)
        {
            tray.Preparing = progress;
        }

        RefreshWindows();
    }

    /// <summary>A model of Hoova goes to the Recycle Bin, never deleted for good. The one in use stays.</summary>
    private async Task TrashAsync(LocalModel model)
    {
        if (_engine is LlamaServerEngine && Preferences.LocalModel == model)
        {
            return;
        }

        // Only the package's copy: the one kept for development outside it is never touched.
        if (ModelDownload.Ready(model, Engines.ModelFolder) is not { } path)
        {
            return;
        }

        try
        {
            StorageFile file = await StorageFile.GetFileFromPathAsync(path);
            await file.DeleteAsync(StorageDeleteOption.Default); // to the Recycle Bin
        }
        catch (Exception e)
        {
            Debug.WriteLine($"Trash: {e.GetType().Name}");
        }

        RefreshWindows();
    }

    /// <summary>
    /// A provider's model (connect in AppDelegate.swift): the key and the model checked by a very small request, then
    /// kept, and used. Returns why it failed, in a sentence, or null.
    /// </summary>
    private async Task<string?> UseRemoteAsync(Provider provider, string model, string key)
    {
        string typed = key.Trim();
        string name = model.Trim();
        string? apiKey = provider.IsLocal() ? "" : typed.Length > 0 ? typed : Preferences.Key(provider);
        if (apiKey is null)
        {
            return AppText.NeedKey(provider.Name());
        }

        IEngine engine = Engines.CreateRemote(provider, name.Length == 0 ? null : name, apiKey, _language);
        try
        {
            await ((RemoteEngine)engine).CheckAsync();
        }
        catch (Exception e)
        {
            await engine.DisposeAsync();
            string asked = name.Length == 0 ? provider.DefaultModel() : name;
            return (e is EngineException failure ? AppText.Failure(failure, provider.Name(), asked) : null)
                ?? AppText.Unreachable(provider.Name());
        }

        if (typed.Length > 0)
        {
            Preferences.SetKey(provider, typed);
            _savedKeys = Preferences.SavedKeys();
        }

        Preferences.SetRemoteModel(provider, name.Length == 0 ? provider.DefaultModel() : name);
        Preferences.Provider = provider;
        _download?.Cancel();
        UseEngine(engine);
        ModelIs(ModelStatus.Ready);
        _ = PrepareAsync(); // the connection opened ahead of time
        RefreshWindows();
        return null;
    }

    /// <summary>What the settings window asks of the app.</summary>
    private sealed class SettingsActions(App app) : ISettingsActions
    {
        public void Trigger(TriggerKey key)
        {
            Preferences.TriggerKey = key;
            app._gesture.Trigger = key;
            app.GestureChanged();
        }

        public string? Shortcut(Shortcut? shortcut)
        {
            if (app._input is not { } input)
            {
                return null;
            }

            if (!input.SetShortcut(shortcut))
            {
                input.SetShortcut(Preferences.Shortcut); // the one before stays
                return AppText.ShortcutTaken;
            }

            Preferences.Shortcut = shortcut;
            Volatile.Write(ref app._shortcutKey, shortcut?.Key ?? 0);
            app.GestureChanged();
            return null;
        }

        public void Language(string setting)
        {
            Preferences.Language = setting;
            Volatile.Write(ref app._languageSetting, setting);
            app.RefreshWindows();
        }

        public void Startup(bool on) => _ = app.SetStartupAsync(on);

        public void UseLocal(string id)
        {
            if (LocalModel.FromId(id) is { } model)
            {
                app.UseLocal(model);
            }
        }

        public void Trash(string id)
        {
            if (LocalModel.FromId(id) is { } model)
            {
                _ = app.TrashAsync(model);
            }
        }

        public Task<string?> UseRemote(Provider provider, string model, string key) => app.UseRemoteAsync(provider, model, key);
    }

    /// <summary>The key or the shortcut changed: the card and the menu say the new gesture.</summary>
    private void GestureChanged()
    {
        string gesture = GestureLabel();
        foreach (Card.CardWindow? card in _cards)
        {
            if (card is not null)
            {
                card.Gesture = gesture;
            }
        }

        RefreshWindows();
    }
}
