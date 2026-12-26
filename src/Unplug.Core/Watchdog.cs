using System.Diagnostics;

namespace Unplug;

public interface IGuard : IDisposable
{
    /// <summary>Call only once the monitors are in a state the user can work with.</summary>
    void Cancel();
}

/// <summary>
/// A second, hidden process that restores the layout if the main one dies or hangs during a change.
/// It must confirm it is running before any monitor is turned off.
/// </summary>
public sealed class Watchdog : IGuard
{
    readonly EventWaitHandle _cancel;
    readonly Process _process;

    public Watchdog(int seconds)
    {
        var id = $"Unplug-{Guid.NewGuid():N}";
        _cancel = new EventWaitHandle(false, EventResetMode.ManualReset, id + "-cancel");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, id + "-ready");
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "watchdog", id, Environment.ProcessId.ToString(), seconds.ToString() }) info.ArgumentList.Add(a);
        _process = Process.Start(info) ?? throw new DisplayException(Loc.T("error.guardStart"));
        if (!ready.WaitOne(10_000))
        {
            _cancel.Set();
            throw new DisplayException(Loc.T("error.guardReady"));
        }
    }

    public void Cancel() => _cancel.Set();

    public void Dispose() { _cancel.Dispose(); _process.Dispose(); }

    public static int Run(Engine engine, string id, int parentId, int seconds)
    {
        using var cancel = EventWaitHandle.OpenExisting(id + "-cancel");
        using var parent = Process.GetProcessById(parentId);
        using (var ready = EventWaitHandle.OpenExisting(id + "-ready")) ready.Set();

        var until = Stopwatch.StartNew();
        while (until.Elapsed.TotalSeconds < seconds && !parent.HasExited)
            if (cancel.WaitOne(250)) return 0;
        if (cancel.WaitOne(0)) return 0;
        return engine.Rescue() ? 0 : 1;
    }
}
