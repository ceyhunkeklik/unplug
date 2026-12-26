#if UITEST
using System.Collections.Concurrent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Unplug.App;

/// <summary>
/// Never part of a normal build. The window runs the real controller by itself, on the real monitors' data, but every
/// change is only simulated: nothing reaches Windows, the tray process or the user's settings.
/// DM_TEST_DIR: folder for settings. DM_TEST_THEME: dark or light. DM_TEST_TEXT: text size factor. DM_TEST_KEYS: "mods,key" to press.
/// DM_TEST_UPDATE: version of the release GitHub seems to have. No request leaves the PC.
/// </summary>
static class UiTest
{
    static readonly BlockingCollection<Action<Controller>> s_queue = [];
    static string Env(string name) => Environment.GetEnvironmentVariable("DM_TEST_" + name) ?? "";

    public static IDisplayApi Api { get; } = new Simulated();
    public static Hotkey? Keys => Env("KEYS").Split(',') is [var mods, var key] ? new Hotkey((HotkeyMods)int.Parse(mods), int.Parse(key)) : null;

    public static double TextFactor => double.TryParse(Env("TEXT"), out var factor) ? factor : 1;

    public static void Prepare(Application app)
    {
        Files.Folder = Env("DIR") is { Length: > 0 } dir ? dir : throw new InvalidOperationException("DM_TEST_DIR is not set");
        if (Env("THEME") is { Length: > 0 } theme) app.RequestedTheme = theme == "dark" ? ApplicationTheme.Dark : ApplicationTheme.Light;
    }

    public static void Start(Action<AppState, bool> publish) => new Thread(() =>
    {
        var c = new Controller(new Engine(Api, Files.LayoutPath, _ => { }), new WindowKeeper(new NoWindows()), Files.ConfigPath, () => new NoGuard());
        c.Changed += () => publish(c.State, true);
        publish(c.State, true);
        foreach (var work in s_queue.GetConsumingEnumerable()) work(c);
    }) { IsBackground = true }.Start();

    public static void Run(Command command) => s_queue.Add(c => c.Run(Protocol.DecodeCommand(Protocol.Encode(command))!));

    /// <summary>Stands in for the Windows text size setting.</summary>
    public static async void EnlargeText(FrameworkElement root)
    {
        double factor = TextFactor;
        if (factor == 1) return;
        await Task.Delay(400);
        void Visit(DependencyObject o)
        {
            if (o is TextBlock t && t.Tag is null) { t.FontSize *= factor; t.Tag = "large"; }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Visit(VisualTreeHelper.GetChild(o, i));
        }
        Visit(root);
    }

    public sealed class FakeGitHub : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            await Task.Delay(300, stop);
            if (request.RequestUri != UpdateChecker.LatestRelease) { await Task.Delay(4000, stop); return new(System.Net.HttpStatusCode.ServiceUnavailable); }
            if (Env("UPDATE") is not { Length: > 0 } version) return new(System.Net.HttpStatusCode.NotFound);
            var assets = string.Join(',', new[] { "x64", "arm64" }.Select(a => $$"""{"name":"Unplug-{{version}}-win-{{a}}-setup.msi","browser_download_url":"https://github.com/x","digest":"sha256:{{new string('0', 64)}}"}"""));
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent($$"""{"tag_name":"v{{version}}","html_url":"https://github.com/ceyhunkeklik/unplug/releases","assets":[{{assets}}]}""") };
        }
    }

    sealed class NoGuard : IGuard { public void Cancel() { } public void Dispose() { } }
    sealed class NoWindows : IWindowApi { public Dictionary<nint, WindowPlace> Read() => []; public void Move(nint window, WindowPlace place) { } }

    sealed class Simulated : IDisplayApi
    {
        readonly WindowsDisplayApi _real = new();
        Topology? _pretend;
        public Topology QueryActive() => _pretend ?? _real.QueryActive();
        public List<Target> ConnectedTargets() => _real.ConnectedTargets();
        public Dictionary<string, Luid> Adapters() => _real.Adapters();
        public (string Key, string Name) Identify(Luid adapter, uint targetId) => _real.Identify(adapter, targetId);
        public Extras ReadExtras(PathInfo path) => _real.ReadExtras(path);
        public int Apply(Topology topology, bool allowChanges) { _pretend = topology; return 0; }
        public int ApplyWindowsDefault() { _pretend = null; return 0; }
        public void WriteExtras(PathInfo path, Extras wanted, Extras current) { }
    }
}
#endif
