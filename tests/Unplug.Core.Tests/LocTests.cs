using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Unplug;
using Xunit;

/// <summary>The language is shared by the whole process, so tests that depend on it do not run at the same time.</summary>
[CollectionDefinition("Language")]
public class LanguageCollection;

[Collection("Language")]
public partial class LocTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    readonly FakeApi _api = new((0, 0, 2560, 1440), (-1920, 0, 1920, 1080));
    Engine MakeEngine() => new(_api, Path.Combine(_dir, "s.json"), _ => { });
    Controller Make() => new(MakeEngine(), new WindowKeeper(new FakeWindows()), Path.Combine(_dir, "c.json"), () => new FakeGuard());
    public LocTests() => Loc.Use("en-US");
    public void Dispose() => Directory.Delete(_dir, true);

    [GeneratedRegex(@"\{\d+\}")] private static partial Regex Placeholder();
    static string Placeholders(string s) => string.Join(' ', Placeholder().Matches(s).Select(m => m.Value).Order());

    public static TheoryData<string> Languages => [.. Loc.Tags];

    [Fact]
    public void Every_windows_display_language_is_there() => Assert.Equal(43, Loc.Tags.Count);

    [Theory, MemberData(nameof(Languages))]
    public void Every_text_is_there(string tag)
    {
        var english = Loc.Read("en-US");
        var texts = Loc.Read(tag);
        Assert.Equal(english.Keys.Order(), texts.Keys.Order());
        Assert.All(texts, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Value), t.Key);
            Assert.Equal(Placeholders(english[t.Key]), Placeholders(t.Value));
            Assert.Equal(-1, Placeholder().Replace(t.Value, "").IndexOfAny(['{', '}', '\n', '\uFFFD']));
        });
        Assert.Equal(tag, CultureInfo.GetCultureInfo(tag).Name);
    }

    [Theory]
    [InlineData("tr-TR", "tr-TR"), InlineData("TR-tr", "tr-TR"), InlineData("de-AT", "de-DE"), InlineData("en", "en-US"), InlineData("en-AU", "en-GB")]
    [InlineData("fr-BE", "fr-FR"), InlineData("pt-AO", "pt-PT"), InlineData("es-AR", "es-MX"), InlineData("zh-HK", "zh-TW"), InlineData("zh-SG", "zh-CN")]
    [InlineData("ar-EG", "ar-SA"), InlineData("is-IS", "en-US"), InlineData("not a language!", "en-US")]
    public void Nearest_language_is_used(string wanted, string expected) => Assert.Equal(expected, Loc.Match(wanted));

    [Fact]
    public void Numbers_follow_the_language()
    {
        Assert.Equal("59.95", Loc.Number(59.951));
        Loc.Use("de-DE");
        Assert.Equal("59,95", Loc.Number(59.951));
        Loc.Use("ar-SA");
        Assert.Equal("59.95", Loc.Number(59.951));
        Assert.True(Loc.RightToLeft);
        Assert.Equal("\u202A2560 × 1440\u202C", Loc.Ltr("2560 × 1440"));
    }

    [Fact]
    public void Changing_the_language_republishes_everything_in_it()
    {
        var c = Make();
        c.Run(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { Language = "en-US" } });
        Assert.Equal("Desktop resolution", c.State.Monitors[0].Details[0].Name);
        int published = 0;
        c.Changed += () => published++;
        c.Run(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { Language = "de-DE" } });
        Assert.Equal(1, published);
        Assert.Equal("de-DE", c.State.Settings.Language);
        Assert.Equal("Desktopauflösung", c.State.Monitors[0].Details[0].Name);
        Assert.Equal("Strg+Alt+Umschalt+1", c.State.Monitors[0].Hotkey.Keys.ToString());

        // The next start comes up in the same language.
        Loc.Use("en-US");
        Make();
        Assert.Equal("de-DE", Loc.Tag);
        Assert.Equal("de-DE", Config.ReadLanguage(Path.Combine(_dir, "c.json")));
    }

    [Fact]
    public void Saved_files_do_not_depend_on_the_language()
    {
        string Saved(string language)
        {
            var api = new FakeApi((0, 0, 2560, 1440), (-1920, 0, 1920, 1080));
            var path = Path.Combine(_dir, language + ".json");
            var c = new Controller(new Engine(api, path, _ => { }), new WindowKeeper(new FakeWindows()), Path.Combine(_dir, "c-" + language), () => new FakeGuard());
            c.Run(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { Language = language } });
            c.SetMonitor("mon501", false);
            return File.ReadAllText(path);
        }
        Assert.Equal(Saved("en-US"), Saved("ar-SA"));
        Assert.Equal(Saved("en-US"), Saved("tr-TR"));
    }

    [Fact]
    public void Preset_and_its_shortcut_are_saved_in_one_step()
    {
        var c = Make();
        var keys = new Hotkey(HotkeyMods.Ctrl | HotkeyMods.Shift, 'G');
        int published = 0;
        c.Changed += () => published++;
        c.Run(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Name = "Games", On = ["mon500"] }, Hotkey = keys });
        Assert.Equal(1, published);
        var p = c.State.Presets.Single();
        Assert.Equal(keys, p.Hotkey.Keys);
        Assert.Contains(c.Hotkeys(), h => h == (HotkeyActions.Preset(p.Id), keys));
        c.RunHotkey(HotkeyActions.Preset(p.Id));
        Assert.True(c.State.Presets.Single().Active);
        Assert.Equal(keys, Make().State.Presets.Single().Hotkey.Keys);

        // Editing without a shortcut removes it.
        c.Run(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Id = p.Id, Name = "Games 2", On = ["mon500"] } });
        Assert.Null(c.State.Presets.Single().Hotkey.Keys);
    }

    [Fact]
    public void Used_shortcut_names_its_owner_and_moves_with_the_preset()
    {
        var c = Make();
        c.Run(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { Language = "en-US" } });
        c.Run(new Command { Cmd = Cmd.Rename, Target = "mon501", Text = "Left" });
        const HotkeyMods mods = HotkeyMods.Ctrl | HotkeyMods.Alt | HotkeyMods.Shift;
        Assert.Equal("Left", c.State.UsedBy(new(mods, '1'), ""));
        Assert.Null(c.State.UsedBy(new(mods, '1'), HotkeyActions.Monitor("mon501")));
        Assert.Equal("Turn on all monitors", c.State.UsedBy(new(mods, '0'), ""));
        Assert.Equal("Next preset", c.State.UsedBy(new(mods, 'P'), ""));
        Assert.Null(c.State.UsedBy(new(mods, 'Q'), ""));

        c.Run(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Name = "Game", On = ["mon500"] }, Hotkey = new(mods, '1') });
        Assert.Equal("Game", c.State.UsedBy(new(mods, '1'), ""));
        Assert.Null(c.State.Monitors[0].Hotkey.Keys);
    }

    [Theory, InlineData("en-US"), InlineData("tr-TR"), InlineData("ar-SA"), InlineData("ja-JP")]
    public void Technical_table_marks_what_is_unknown(string language)
    {
        Loc.Use(language);
        var engine = MakeEngine();
        engine.SetActive(new HashSet<string> { "mon500" });
        var states = engine.All();
        List<MonitorFacts> facts =
        [
            new() { Key = "mon500", Name = "M500", On = true, State = states.First(s => s.On), Technology = 10, RawEdid = Samples.Oled, Edid = Edid.Parse(Samples.Oled), Peak = 1015, Modes = [(3840, 2160, [240, 60])] },
            new() { Key = "mon501", Name = "M501", State = states.First(s => !s.On), Technology = 5, RawEdid = [1, 2], Edid = null },
            new() { Key = "other", Name = "" },
        ];
        var known = new List<MonitorInfo> { new() { Key = "mon501", Number = 1, Name = "Left" }, new() { Key = "mon500", Number = 2, Name = "Main" } };
        var t = TechTable.Build(facts, known);
        Assert.Equal(["1. Left", "2. Main", Loc.T("monitor.unnamed")], t.Titles);
        Assert.Equal([Loc.T("tech.lastKnown"), Loc.T("state.on"), Loc.T("state.off")], t.Notes);
        Assert.All(t.Groups.SelectMany(g => g.Rows), r => { Assert.Equal(3, r.Values.Length); Assert.All(r.Values, v => Assert.NotEqual("", v)); });

        string[] Values(string key) => t.Groups.SelectMany(g => g.Rows).First(r => r.Name == Loc.T(key)).Values;
        Assert.Equal([Loc.T("tech.none"), Loc.Ltr("ASUS (AUS)"), Loc.T("tech.none")], Values("row.manufacturer"));
        Assert.Equal([Loc.T("tech.offNone"), Loc.Ltr("3840 × 2160\n    240, 60 Hz"), Loc.T("tech.offNone")], Values("row.modes"));
        Assert.Contains("48–240 Hz", Values("row.variable")[1]);

        var text = t.ToText();
        Assert.DoesNotContain('\u202A', text);
        Assert.Contains("3840 × 2160: 240, 60 Hz", text);
        Assert.Contains("000  00 FF FF FF FF FF FF 00", text);
        Assert.All(t.Groups, g => Assert.Contains(g.Title, text));
    }
}
