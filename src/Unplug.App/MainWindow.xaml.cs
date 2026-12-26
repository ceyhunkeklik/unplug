using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;

namespace Unplug.App;

public sealed partial class MainWindow : Window
{
    string? _dismissed;
    AppUpdate? _dismissedUpdate;

    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint window, int index, nint value);

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));

        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(1080 * scale), area.Width), h = Math.Min((int)(800 * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)(760 * scale);
            p.PreferredMinimumHeight = (int)(520 * scale);
        }

        void MatchTitleBar() => AppWindow.TitleBar.PreferredTheme = Root.ActualTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
        Root.ActualThemeChanged += (_, _) => MatchTitleBar();
        MatchTitleBar();

        Problem.Closed += (_, _) => _dismissed = App.Client.State.Error;
        App.Client.Changed += Update;
        UpdateBar.Closed += (_, _) => _dismissedUpdate = App.Updater.Update;
        App.Updater.Changed += ShowUpdate;
        App.Client.LanguageChanged += () => { ShowLanguage(); ShowUpdate(); Open(new SuppressNavigationTransitionInfo(), languageChanged: true); };
        ShowLanguage();
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        AppWindow.MoveInZOrderAtTop();
        Activate();
    }

    void ShowLanguage()
    {
        double widest = 0;
        foreach (var item in Nav.MenuItems.Concat(Nav.FooterMenuItems).Cast<NavigationViewItem>())
        {
            var text = Loc.T((string)item.Tag);
            item.Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
            AutomationProperties.SetName(item, text);
            ToolTipService.SetToolTip(item, text);
            var probe = new TextBlock { Text = text };
#if UITEST
            probe.FontSize *= UiTest.TextFactor;
#endif
            probe.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, probe.DesiredSize.Width);
        }
        // 72: the icon and the space around the text
        Nav.OpenPaneLength = Math.Clamp(widest + 72, 220, 270);
        Root.Language = App.TextLanguage;
        // Moves the window's own minimise, maximise and close buttons to the other side as well. The title bar
        // measures the space for them when the direction of the content changes, so this comes first.
        const int exStyle = -20, layoutRtl = 0x400000;
        nint window = WinRT.Interop.WindowNative.GetWindowHandle(this), style = GetWindowLongPtrW(window, exStyle);
        SetWindowLongPtrW(window, exStyle, Loc.RightToLeft ? style | layoutRtl : style & ~layoutRtl);
        Root.FlowDirection = Loc.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    void Update()
    {
        var (state, connected) = (App.Client.State, App.Client.Connected);
        if (connected) App.Updater.CheckAtStart(state.Settings.CheckForUpdates);
        Working.Visibility = state.Busy || !connected ? Visibility.Visible : Visibility.Collapsed;
        if (state.Error is null) _dismissed = null;
        var problem = connected ? state.Error : Loc.T("connecting");
        Problem.Severity = connected ? InfoBarSeverity.Error : InfoBarSeverity.Informational;
        Problem.IsClosable = connected;
        Problem.Message = problem ?? "";
        Problem.IsOpen = problem is not null && problem != _dismissed;
    }

    void ShowUpdate()
    {
        var u = App.Updater;
        if (u.Update is { } update)
        {
            UpdateBar.Title = Loc.T("update.title");
            UpdateBar.Message = u.Status;
            Downloading.Visibility = u.Downloading ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(Downloading, u.Status);
            Install.Content = Loc.T("update.install");
            Install.Visibility = u.CanInstall ? Visibility.Visible : Visibility.Collapsed;
            Install.IsEnabled = !u.Busy;
            Notes.Content = Loc.T("update.notes");
            Notes.NavigateUri = update.ReleasePage;
        }
        // Every check makes a new object, so "Check now" shows a closed bar again.
        UpdateBar.IsOpen = u.Update is not null && !ReferenceEquals(u.Update, _dismissedUpdate);
    }

    async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (await App.Updater.InstallAsync()) Close();
    }

    void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args) => Open(new EntranceNavigationTransitionInfo());

    void Open(NavigationTransitionInfo transition, bool languageChanged = false)
    {
        var page = (Nav.SelectedItem as NavigationViewItem)?.Tag switch
        {
            "nav.presets" => typeof(PresetsPage),
            "nav.tech" => typeof(TechPage),
            "nav.hotkeys" => typeof(HotkeysPage),
            "nav.settings" => typeof(SettingsPage),
            _ => typeof(MonitorsPage),
        };
        Pages.Navigate(page, languageChanged, transition);
        Pages.BackStack.Clear();
#if UITEST
        UiTest.EnlargeText(Root);
#endif
    }
}
