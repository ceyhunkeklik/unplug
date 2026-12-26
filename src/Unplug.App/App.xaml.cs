using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Unplug.App;

public partial class App : Application
{
    MainWindow? _window;
#if UITEST
    readonly EventWaitHandle _show = new(false, EventResetMode.AutoReset, "Unplug-UiTest-" + Path.GetFileName(Environment.GetEnvironmentVariable("DM_TEST_DIR")), out s_isFirst);
#else
    readonly EventWaitHandle _show = new(false, EventResetMode.AutoReset, "Unplug-Show", out s_isFirst);
#endif
    static bool s_isFirst;

    public static Client Client { get; private set; } = null!;
    public static Updater Updater { get; } = new();

    public App()
    {
        UnhandledException += (_, e) => Files.LogError(e.Exception);
#if UITEST
        UiTest.Prepare(this);
#endif
        Loc.Start(Config.ReadLanguage(Files.ConfigPath));
        UseLanguageForControls();
        InitializeComponent();
    }

    /// <summary>For the text inside Windows' own controls, such as the text box menu.</summary>
    public static void UseLanguageForControls() => Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = Loc.Tag;

    /// <summary>
    /// Chinese and Japanese share characters that are drawn differently, so text needs to know its language. Arabic is
    /// left out because its text would get Arabic digits next to the Western ones in names and sizes.
    /// </summary>
    public static string TextLanguage => Loc.RightToLeft ? "en-US" : Loc.Tag;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (!s_isFirst)
        {
            _show.Set();
            Exit();
            return;
        }
        var ui = DispatcherQueue.GetForCurrentThread();
        Client = new Client(ui);
        _window = new MainWindow();
        _window.Activate();
        Client.Start();
        // A second start only brings this window forward.
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => ui.TryEnqueue(() => _window.BringToFront()), null, Timeout.Infinite, false);
    }
}
