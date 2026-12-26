using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;

namespace Unplug.App;

public sealed partial class SettingsPage : StatePage
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Unplug";
    static readonly List<(string Tag, string Name)> s_languages =
        [.. Loc.Tags.Select(t => (t, Loc.Read(t)["language.name"])).OrderBy(l => l.Item2, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("en-US"), true))];
    bool _updating;

    public SettingsPage()
    {
        InitializeComponent();
        About.Text = $"Unplug {Updater.CurrentVersion}";
        if (StorePackage.IsCurrent) UpdatesCard.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => { App.Updater.Changed += ShowUpdate; ShowUpdate(); };
        Unloaded += (_, _) => App.Updater.Changed -= ShowUpdate;
        var windows = Loc.Match("");
        Languages.Items.Add(new ComboBoxItem { Tag = "", Content = Loc.T("settings.followWindows", s_languages.Find(l => l.Tag == windows).Name) });
        foreach (var (tag, name) in s_languages) Languages.Items.Add(new ComboBoxItem { Tag = tag, Content = name });
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        // Choosing a language creates this page again, so the keyboard must return to the list.
        if (e.Parameter is true) Loaded += (_, _) => Languages.Focus(FocusState.Programmatic);
    }

    protected override void Show(AppState s)
    {
        _updating = true;
        if (StorePackage.IsCurrent) _ = ShowStartupTaskAsync();
        else using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) Startup.IsOn = run?.GetValue(RunName) is not null;
        KeepWindows.IsOn = s.Settings.RestoreWindows;
        KeepOff.IsOn = s.Settings.KeepOffAfterSleep;
        Updates.IsOn = s.Settings.CheckForUpdates;
        Languages.SelectedItem = Languages.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.Settings.Language) ?? Languages.Items[0];
        _updating = false;
    }

    void ShowUpdate()
    {
        CheckNow.IsEnabled = !App.Updater.Busy;
        UpdateStatus.Text = App.Updater.Status;
        UpdateStatus.Visibility = UpdateStatus.Text == "" ? Visibility.Collapsed : Visibility.Visible;
    }

    async void CheckNow_Click(object sender, RoutedEventArgs e) => await App.Updater.CheckAsync();

    async Task ShowStartupTaskAsync()
    {
        bool on = await StorePackage.StartsWithWindowsAsync();
        // The page may be filling itself in again by now, so the flag goes back to what it was.
        (bool before, _updating) = (_updating, true);
        Startup.IsOn = on;
        _updating = before;
    }

    async void Startup_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        if (StorePackage.IsCurrent)
        {
            await StorePackage.StartWithWindowsAsync(Startup.IsOn);
            // Windows can refuse, so the switch shows what really happened.
            await ShowStartupTaskAsync();
            return;
        }
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (Startup.IsOn) run.SetValue(RunName, $"\"{Path.Combine(AppContext.BaseDirectory, "Unplug.Tray.exe")}\"");
        else run.DeleteValue(RunName, false);
    }

    void Setting_Toggled(object sender, RoutedEventArgs e) => Save();
    void Language_SelectionChanged(object sender, SelectionChangedEventArgs e) => Save();

    void Save()
    {
        if (_updating) return;
        var language = (string)((ComboBoxItem)Languages.SelectedItem).Tag;
        Send(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { RestoreWindows = KeepWindows.IsOn, KeepOffAfterSleep = KeepOff.IsOn, CheckForUpdates = Updates.IsOn, Language = language } });
    }
}
