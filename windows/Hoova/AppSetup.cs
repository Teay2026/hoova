using System.Diagnostics;
using System.Text.Json;
using Hoova.Core;
using Hoova.Gesture;
using Hoova.Settings;
using Hoova.Setup;
using Hoova.Tray;
using DrawingPoint = System.Drawing.Point;

namespace Hoova;

/// <summary>
/// The welcome window, at the first launch, as AppDelegate.swift runs it on the Mac with Setup.swift: Hoova sleeps until
/// the gesture is made in the window, then the key, the model and its download, the language, and the trial on the
/// sample sentence, with the real card. It comes back where it was left until it is over. Interface thread.
/// </summary>
public partial class App
{
    private SetupWindow? _setup;
    private FlightWindow? _flight;
    private bool _awake;
    private bool _trialDone;
    private bool _powerToysConflict;

    /// <summary>At launch while the welcome is not over, and from « Terminer l'installation… » in the menu.</summary>
    private async Task OpenSetupAsync()
    {
        _setup ??= new SetupWindow();
        _savedKeys = Preferences.SavedKeys();
        _powerToysConflict = PowerToysFindsMouse();
        await RefreshStartupAsync();
        _setup.Show(CurrentSetup(), new SetupActions(this));
    }

    private SetupState CurrentSetup()
    {
        string folder = Engines.ModelFolder;
        Provider? remote = _engine is RemoteEngine ? Preferences.Provider : null;
        string? local = _preparing
            ?? (Preferences.ModelChosen && _engine is LlamaServerEngine ? Preferences.LocalModel.Id : null);
        return new SetupState
        {
            Step = Preferences.SetupStep,
            Awake = _awake,
            TriggerKey = Preferences.TriggerKey,
            PowerToysConflict = _powerToysConflict,
            Startup = _startup,
            Memory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            FreeSpace = FreeSpace(folder),
            Ready = LocalModel.All.Where(model => Engines.ModelPath(model) is not null).Select(model => model.Id).ToHashSet(),
            Started = LocalModel.All
                .Where(model => Engines.ModelPath(model) is null && ModelDownload.Downloaded(model, folder) > 0)
                .ToDictionary(model => model.Id, model => ModelDownload.Downloaded(model, folder) / (double)model.Size),
            Local = local,
            Remote = remote,
            RemoteModel = remote is { } provider ? Preferences.RemoteModel(provider) ?? provider.DefaultModel() : null,
            SavedKeys = _savedKeys,
            Preparing = _preparing is null ? null : _progress,
            Failure = _downloadFailure,
            ModelReady = Preferences.ModelChosen && _preparing is null && _modelStatus == ModelStatus.Ready,
            Language = _languageSetting,
            TrialDone = _trialDone,
        };
    }

    /// <summary>
    /// The gesture, made in one of Hoova's own windows. In the welcome window, it is the welcome's: on the first screen,
    /// Hoova wakes up; at the trial, it explains the word of the sample sentence with the real card. Elsewhere (the
    /// settings, the menu), it does nothing, as on the Mac.
    /// </summary>
    private void SetupGesture(DrawingPoint pointer)
    {
        if (_setup is not { IsInFront: true } setup)
        {
            return;
        }

        if (Preferences.SetupStep == SetupStep.Welcome && !_awake)
        {
            _awake = true;
            RefreshWindows();
        }
        else if (setup.CaptureAt(pointer) is { } capture)
        {
            _ = ExplainAsync(pointer, selectionLikely: false, screen: null, given: capture);
        }
    }

    /// <summary>An explanation of the sample sentence showed: the trial succeeded.</summary>
    private void TrialExplained()
    {
        if (!_trialDone)
        {
            _trialDone = true;
            RefreshWindows();
        }
    }

    /// <summary>
    /// A step of the welcome, kept to come back there after a relaunch. The last one closes the window, and Hoova flies
    /// from the page to its icon, as on the Mac.
    /// </summary>
    private void GoSetup(SetupStep step)
    {
        Preferences.SetupStep = step;
        if (step == SetupStep.Done)
        {
            CaptureAnchor? hoova = _setup?.HoovaOnScreen();
            _setup?.Close();
            if (hoova is { } from)
            {
                _flight ??= new FlightWindow();
                _flight.Fly(from, _tray?.IconRect() ?? NearTheClock());
            }
        }

        RefreshWindows();
    }

    /// <summary>
    /// Where the notification area is, when Windows does not tell where the icon is: the taskbar's end, near the clock,
    /// on the main screen.
    /// </summary>
    private static unsafe Windows.Win32.Foundation.RECT NearTheClock()
    {
        Windows.Win32.Graphics.Gdi.HMONITOR monitor = Windows.Win32.PInvoke.MonitorFromPoint(
            default, Windows.Win32.Graphics.Gdi.MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new Windows.Win32.Graphics.Gdi.MONITORINFO { cbSize = (uint)sizeof(Windows.Win32.Graphics.Gdi.MONITORINFO) };
        Windows.Win32.PInvoke.GetMonitorInfo(monitor, ref info);
        int x = info.rcMonitor.right - 160;
        int y = (info.rcWork.bottom + info.rcMonitor.bottom) / 2;
        return new Windows.Win32.Foundation.RECT { left = x - 12, top = y - 12, right = x + 12, bottom = y + 12 };
    }

    private static long FreeSpace(string folder)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder)) ?? folder).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// PowerToys runs with Find My Mouse on: by default, it also answers a double tap on the left Ctrl. Its settings say
    /// which of its utilities are on, in the user's local folder.
    /// </summary>
    private static bool PowerToysFindsMouse()
    {
        try
        {
            Process[] running = Process.GetProcessesByName("PowerToys");
            bool runs = running.Length > 0;
            foreach (Process process in running)
            {
                process.Dispose();
            }

            if (!runs)
            {
                return false;
            }

            string file = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "PowerToys", "settings.json");
            using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(file));
            return settings.RootElement.TryGetProperty("enabled", out JsonElement enabled)
                && enabled.TryGetProperty("FindMyMouse", out JsonElement on) && on.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>What the welcome window asks of the app.</summary>
    private sealed class SetupActions(App app) : ISetupActions
    {
        public void Go(SetupStep step) => app.GoSetup(step);

        public void Wake()
        {
            app._awake = true;
            app.RefreshWindows();
        }

        public void SetTrigger(TriggerKey key)
        {
            Preferences.TriggerKey = key;
            app._gesture.Trigger = key;
            app.GestureChanged();
        }

        public void SetStartup(bool on) => _ = app.SetStartupAsync(on);

        public void UseLocal(string id)
        {
            if (LocalModel.FromId(id) is { } model)
            {
                app.UseLocal(model);
            }
        }

        public Task<string?> UseRemote(Provider provider, string model, string key) => app.UseRemoteAsync(provider, model, key);

        public void Retry()
        {
            if (app._asked is { } model)
            {
                app.UseLocal(model);
            }
        }

        public void SetLanguage(string setting)
        {
            Preferences.Language = setting;
            Volatile.Write(ref app._languageSetting, setting);
            app.RefreshWindows();
        }

        public void OpenSettings() => _ = app.OpenSettingsAsync();
    }
}
