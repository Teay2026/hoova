using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Hoova;

/// <summary>
/// The entry point. Hoova runs once: a second launch ends at once, so there is never a second icon
/// nor a second keyboard watcher.
/// </summary>
public static class Program
{
    [STAThread]
    private static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (!AppInstance.FindOrRegisterForKey("Hoova").IsCurrent)
        {
            return;
        }

        Application.Start(parameters =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
    }
}
