using System.Diagnostics;
using Unplug;
using Unplug.Tray;

Loc.Start("");
var engine = new Engine(new WindowsDisplayApi(), Files.LayoutPath);

if (args is ["watchdog", var id, var parent, var seconds])
    return Watchdog.Run(engine, id, int.Parse(parent), int.Parse(seconds));

using var single = new Mutex(true, "Unplug-Tray", out bool first);
if (!first)
{
    TrayIcon.OpenWindow();
    return 0;
}

// Longer than any change can take, including its retries.
var controller = new Controller(engine, new WindowKeeper(new WindowsWindowApi()), Files.ConfigPath, () => new Watchdog(60));
using var worker = new Worker(controller);
return new TrayIcon(worker).Run();
