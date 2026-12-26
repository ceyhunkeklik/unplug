using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace Unplug.App;

/// <summary>What differs when the app runs from its Microsoft Store package. See docs/store.md.</summary>
static class StorePackage
{
    // The task in Package.appxmanifest.
    const string TaskId = "UnplugTray";
    const int ErrorInsufficientBuffer = 122;

    /// <summary>Whether this copy runs from the package, not from the installer or the portable zip.</summary>
    public static bool IsCurrent { get; } = HasPackage();

    static bool HasPackage()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, 0) == ErrorInsufficientBuffer;
    }

    public static async Task<bool> StartsWithWindowsAsync() =>
        (await StartupTask.GetAsync(TaskId)).State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    public static async Task StartWithWindowsAsync(bool on)
    {
        var task = await StartupTask.GetAsync(TaskId);
        if (!on) task.Disable();
        // Once the user has turned it off in Windows, only Windows' own settings can turn it on again.
        else if (task.State == StartupTaskState.DisabledByUser) await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
        else await task.RequestEnableAsync();
    }

    [DllImport("kernel32.dll")]
    static extern int GetCurrentPackageFullName(ref uint length, nint name);
}
