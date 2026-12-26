using System.Text;

namespace Unplug;

public sealed record TechRow(string Name, string[] Values);
public sealed record TechGroup(string Title, List<TechRow> Rows);

/// <summary>The comparison table on the technical info page: one column per monitor, text ready to show.</summary>
public sealed record TechTable(string[] Titles, string[] Notes, List<TechGroup> Groups, string[] RawEdid)
{
    public static TechTable Build(IReadOnlyList<MonitorFacts> facts, IReadOnlyList<MonitorInfo> known)
    {
        var columns = facts.Select(f => (Facts: f, Info: known.FirstOrDefault(m => m.Key == f.Key))).OrderBy(c => c.Info?.Number ?? int.MaxValue).ToList();
        var groups = new List<TechGroup>();

        void Row(string key, Func<MonitorFacts, string?> value, bool live = false) => groups[^1].Rows.Add(new(Loc.T(key),
            [.. columns.Select(c => value(c.Facts) is { Length: > 0 } v ? Loc.Ltr(v) : Loc.T(live && !c.Facts.On ? "tech.offNone" : "tech.none"))]));
        void Group(string key) => groups.Add(new(Loc.T(key), []));
        // Windows and monitors both use 0 for a brightness they do not know.
        static double? Known(double? v) => v > 0 ? v : null;
        static string? Nits(double? v) => v is { } n ? $"{Loc.Number(n, n < 1 ? "0.####" : "0")} cd/m²" : null;
        static string? Dpi((uint X, uint Y)? d) => d is { } v ? v.X == v.Y ? $"{v.X}" : $"{v.X} × {v.Y}" : null;

        Group("group.identity");
        Row("row.manufacturer", f => f.Edid is { } e ? Maker(e.Manufacturer) : null);
        Row("row.model", f => f.Edid?.Model ?? f.Name);
        Row("row.productCode", f => f.Edid?.ProductCode.ToString("X4"));
        Row("row.serial", f => f.Edid?.Serial);
        Row("row.made", f => f.Edid is not { Year: { } year } e ? null : e.IsModelYear ? Loc.T("value.modelYear", year.ToString()) : e.Week is { } w ? Loc.T("value.week", w, year.ToString()) : year.ToString());
        Row("row.edidVersion", f => f.Edid?.Version);

        Group("group.connection");
        Row("row.connector", f => f.Technology is { } t ? Connector(t) : null);
        Row("row.graphicsCard", f => f.State?.Extras.GraphicsCard);
        Row("row.driver", f => f.DriverVersion, true);
        Row("row.driverDate", f => f.DriverDate?.ToString("yyyy-MM-dd"), true);
        Row("row.windowsName", f => f.State?.Extras.GdiName);
        Row("row.devicePath", f => f.Key);

        Group("group.signal");
        Row("row.signalResolution", f => f.State?.Signal is { ActiveW: > 0 } s ? $"{s.ActiveW} × {s.ActiveH}" : null);
        Row("row.desktopResolution", f => f.State?.Source is { Width: > 0 } s ? $"{s.Width} × {s.Height}" : null);
        Row("row.refreshRate", f => f.State is { Hz: > 0 } s ? $"{Loc.Number(s.Hz, "0.###")} Hz" : null);
        Row("row.totalRaster", f => f.State?.Signal is { TotalW: > 0 } s ? $"{s.TotalW} × {s.TotalH}" : null);
        Row("row.pixelClock", f => f.State?.Signal is { PixelRate: > 0 } s ? $"{Loc.Number(s.PixelRate / 1e6)} MHz" : null);
        Row("row.horizontalFrequency", f => f.State?.Signal is { HSyncDen: > 0, HSyncNum: > 0 } s ? $"{Loc.Number((double)s.HSyncNum / s.HSyncDen / 1000)} kHz" : null);
        Row("row.scan", f => f.State?.Signal.ScanLine switch { 1 => Loc.T("value.progressive"), 2 or 3 => Loc.T("value.interlaced"), _ => null });
        Row("row.colorFormat", f => f.ColorEncoding switch { 0 => "RGB", 1 => "YCbCr 4:4:4", 2 => "YCbCr 4:2:2", 3 => "YCbCr 4:2:0", _ => null }, true);
        Row("row.bits", f => f.State?.Extras.BitsPerColor is > 0 and var bits ? $"{bits} bit" : null);

        Group("group.panel");
        Row("row.size", f => f.Edid?.SizeMm is { } s ? $"{Loc.Number(s.W, "0.#")} × {Loc.Number(s.H, "0.#")} mm" : null);
        Row("row.diagonal", f => f.Edid?.Inches is { } i ? Loc.T("value.inches", Loc.Number(i, "0.0")) : null);
        Row("row.density", f => f.Edid is { Inches: > 0 and var i, Native: { } n } ? $"{Loc.Number(Math.Sqrt((double)n.W * n.W + (double)n.H * n.H) / i, "0")} PPI" : null);
        Row("row.aspect", f => f.Edid?.Native is { } n ? Aspect(n.W, n.H) : null);
        Row("row.native", f => f.Edid?.Native is { } n ? $"{n.W} × {n.H}" : null);

        Group("group.color");
        Row("row.hdr", f => f.State is { } s ? Hdr(s.Extras) : null);
        Row("row.hdrFormats", f => f.Edid is { } e ? string.Join(", ", e.HdrFormats) : null);
        Row("row.peak", f => Nits(f.Peak ?? f.Edid?.Peak));
        Row("row.fullFrame", f => Nits(f.FullFrame ?? f.Edid?.FullFrame));
        Row("row.minimum", f => Nits(Known(f.Minimum) ?? Known(f.Edid?.Minimum)));
        // Outside HDR, Windows does not control the brightness and only returns a placeholder.
        Row("row.sdrWhite", f => f.State?.Extras is { Hdr: true, SdrWhite: { } w } ? Nits(w * 80 / 1000.0) : null);
        Row("row.primaries", f => f.Edid?.Primaries is { } p ? string.Join("\n", p.Select((c, i) => $"{"RGBW"[i]}  {Loc.Number(c.X, "0.000")} / {Loc.Number(c.Y, "0.000")}")) : null);
        Row("row.gamma", f => f.Edid?.Gamma is { } g ? Loc.Number(g, "0.0#") : null);
        Row("row.profile", f => f.State?.Extras.ColorProfile is { } c ? FileName(c) : null);

        Group("group.refresh");
        Row("row.range", f => f.Edid?.Range is { } r ? $"{r.Min}–{r.Max} Hz" : null);
        Row("row.variable", f => f.Edid?.Variable is { } r ? $"{r.Min}–{r.Max} Hz\n{string.Join(", ", f.Edid.VariableKinds)}" : null);

        Group("group.desktop");
        Row("row.scale", f => f.State?.Extras.ScalePercent is { } s ? Percent(s) : null);
        Row("row.effectiveDpi", f => Dpi(f.EffectiveDpi), true);
        Row("row.rawDpi", f => Dpi(f.RawDpi), true);
        Row("row.orientation", f => f.State is { } s ? Orientation(s.Path.Rotation) : null);
        Row("row.position", f => f.State is { } s ? $"{s.Source.X}, {s.Source.Y}" : null);

        Group("group.modes");
        Row("row.modes", f => string.Join("\n", f.Modes.Select(m => $"{m.W} × {m.H}{(m.Hz.Length == 0 ? "" : $"\n    {string.Join(", ", m.Hz)} Hz")}")), true);

        return new TechTable(
            [.. columns.Select(c => c.Info is { } m ? $"{m.Number}. {m.Name}" : NameOf(c.Facts.Name, c.Facts.Technology))],
            [.. columns.Select(c => c.Facts.On ? Loc.T("state.on") : c.Facts.State is null ? Loc.T("state.off") : Loc.T("tech.lastKnown"))],
            groups,
            [.. columns.Select(c => c.Facts.RawEdid is { } raw ? Hex(raw) : Loc.T("tech.none"))]);
    }

    /// <summary>Tab separated, so it also pastes into a spreadsheet as a table.</summary>
    public string ToText()
    {
        var s = new StringBuilder("Unplug");
        void Line(string name, IEnumerable<string> values) => s.Append('\n').Append(name).Append('\t').AppendJoin('\t', values.Select(v => v.Replace("\n    ", ": ").Replace("\n", "; ")));
        s.Append('\n');
        Line("", Titles);
        Line("", Notes);
        foreach (var g in Groups)
        {
            s.Append("\n\n").Append(g.Title);
            foreach (var r in g.Rows) Line(r.Name, r.Values);
        }
        s.Append("\n\n").Append(Loc.T("group.edid"));
        for (int i = 0; i < Titles.Length; i++) s.Append('\n').Append(Titles[i]).Append('\n').Append(RawEdid[i]).Append('\n');
        // The invisible direction marks only matter on screen.
        return s.Replace("\u202A", "").Replace("\u202C", "").Replace("\n", Environment.NewLine).ToString();
    }

    static string Hex(byte[] raw) => string.Join("\n", raw.Chunk(16).Select((line, i) => $"{i * 16:X3}  {string.Join(' ', line.Select(b => b.ToString("X2")))}"));

    public static string FileName(string path) => path[(path.LastIndexOf('\\') + 1)..];

    public static string Percent(int value) => Loc.T("value.percent", value);

    /// <summary>Built-in panels usually have no name of their own.</summary>
    public static string NameOf(string name, uint? technology) => name != "" ? name
        : Loc.T(technology is 0x80000000 or 11 or 6 ? "monitor.builtIn" : "monitor.unnamed");

    public static string Hdr(Extras e) => Loc.T(e.HdrSupported == false ? "value.notSupported" : e.Hdr switch { true => "state.on", false => "state.off", _ => "value.unknown" });

    public static string Orientation(uint rotation) => Loc.T(rotation switch { 2 => "value.portrait", 3 => "value.landscapeFlipped", 4 => "value.portraitFlipped", _ => "value.landscape" });

    public static string Connector(uint technology) => technology switch
    {
        0 => "VGA", 1 => "S-Video", 2 => "Composite", 3 => "Component", 4 => "DVI", 5 => "HDMI", 9 => "SDI", 10 => "DisplayPort", 11 => "Embedded DisplayPort (eDP)", 6 => "LVDS",
        15 => "Miracast", 18 => "DisplayPort (USB4)", 16 or 17 => Loc.T("value.virtual"), 0x80000000 => Loc.T("value.internal"), _ => Loc.T("value.other", technology),
    };

    static string Aspect(int w, int h)
    {
        double r = (double)Math.Max(w, h) / Math.Min(w, h);
        (double R, string Name)[] usual = [(1, "1:1"), (5 / 4.0, "5:4"), (4 / 3.0, "4:3"), (3 / 2.0, "3:2"), (16 / 10.0, "16:10"), (16 / 9.0, "16:9"), (21 / 9.0, "21:9"), (32 / 9.0, "32:9")];
        var near = usual.MinBy(u => Math.Abs(u.R / r - 1));
        return Math.Abs(near.R / r - 1) < 0.03 ? near.Name : $"{Loc.Number(r)}:1";
    }

    /// <summary>The three-letter code is what the monitor reports; the name comes from the public PNP ID list.</summary>
    static string Maker(string code) => (code switch
    {
        "ACI" or "AUS" => "ASUS", "ACR" => "Acer", "AOC" => "AOC", "APP" => "Apple", "AUO" => "AU Optronics", "BNQ" => "BenQ", "BOE" => "BOE", "CMN" => "Innolux", "CSO" => "CSOT",
        "DEL" => "Dell", "ENC" => "EIZO", "FUS" => "Fujitsu", "GBT" => "Gigabyte", "GSM" => "LG", "HPN" or "HWP" => "HP", "HSD" => "HannStar", "IVM" => "iiyama", "LEN" => "Lenovo",
        "LGD" => "LG Display", "MED" => "Medion", "MSI" => "MSI", "NEC" => "NEC", "PHL" => "Philips", "SAM" => "Samsung", "SDC" => "Samsung Display", "SHP" => "Sharp", "SNY" => "Sony",
        "TSB" => "Toshiba", "VIZ" => "Vizio", "VSC" => "ViewSonic", "XMI" => "Xiaomi", _ => "",
    }) is { Length: > 0 } name && name != code ? $"{name} ({code})" : code;
}
