using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Unplug.App;

/// <summary>
/// Looks for a newer release and, when the user asks, downloads its installer, checks it and starts it. An installed copy
/// updates through the installer; a portable copy links to the release page. Use on the UI thread.
/// </summary>
public sealed class Updater
{
    enum Step { None, Checking, UpToDate, CheckFailed, Available, Downloading, InstallFailed }

#if UITEST
    readonly UpdateChecker _checker = new(new HttpClient(new UiTest.FakeGitHub()));
#else
    readonly UpdateChecker _checker = new(new HttpClient { Timeout = TimeSpan.FromMinutes(10) });
#endif
    Step _step;
    bool _started;

    /// <summary>The full version, such as 1.0.0-rc.1.</summary>
    public static string CurrentVersion { get; } =
        ReleaseVersion.Clean(typeof(Updater).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion);

    /// <summary>Whether this copy was installed by the Windows Installer package, so that it can update itself.</summary>
    public static bool IsInstalled { get; } =
#if UITEST
        true;
#else
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unplug"), StringComparison.OrdinalIgnoreCase);
#endif

    public event Action? Changed;
    public AppUpdate? Update { get; private set; }
    public bool Busy => _step is Step.Checking or Step.Downloading;
    public bool Downloading => _step == Step.Downloading;
    public bool CanInstall => IsInstalled && Update?.Installer is not null;

    /// <summary>In the current language, empty before the first check.</summary>
    public string Status => _step switch
    {
        Step.Checking => Loc.T("update.checking"),
        Step.UpToDate => Loc.T("update.upToDate"),
        Step.CheckFailed => Loc.T("update.checkFailed"),
        Step.Available => Loc.T("update.available", Update!.Version, CurrentVersion),
        Step.Downloading => Loc.T("update.downloading", Update!.Version),
        Step.InstallFailed => Loc.T("update.installFailed"),
        _ => "",
    };

    /// <summary>Checks once per start, unless the user turned that off. The Microsoft Store updates its own copy.</summary>
    public void CheckAtStart(bool allowed)
    {
        if (_started || StorePackage.IsCurrent) return;
        _started = true;
        if (allowed) _ = CheckAsync();
    }

    public async Task CheckAsync()
    {
        if (Busy) return;
        Go(Step.Checking);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            Update = await _checker.CheckAsync(CurrentVersion, RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64", timeout.Token);
            Go(Update is null ? Step.UpToDate : Step.Available);
        }
        // Being offline is normal, so it is shown in Settings but not logged.
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidDataException or IOException)
        {
            Debug.WriteLine(e);
            Update = null;
            Go(Step.CheckFailed);
        }
    }

    /// <summary>Returns true once the installer runs. The window must close then, so that its files can be replaced.</summary>
    public async Task<bool> InstallAsync()
    {
        if (Busy || !CanInstall) return false;
        Go(Step.Downloading);
        var path = Path.Combine(Path.GetTempPath(), "Unplug-update", "Unplug-setup.msi");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var file = File.Create(path)) await _checker.DownloadAsync(Update!.Installer!, file, CancellationToken.None);
#if !UITEST
            // Windows asks for administrator approval. The installer closes and restarts the background program.
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), (string[])["/i", path]) { UseShellExecute = false })?.Dispose();
#endif
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Files.LogError(e);
            try { File.Delete(path); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Debug.WriteLine(x); }
            Go(Step.InstallFailed);
            return false;
        }
    }

    void Go(Step step)
    {
        _step = step;
        Changed?.Invoke();
    }
}
