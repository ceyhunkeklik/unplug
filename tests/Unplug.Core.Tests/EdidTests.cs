using Unplug;
using Xunit;

public class EdidTests
{
    static byte[] Fix(byte[] b)
    {
        for (int o = 0; o + 128 <= b.Length; o += 128) b[o + 127] = (byte)(256 - b.AsSpan(o, 127).ToArray().Sum(x => x) % 256);
        return b;
    }

    static byte[] With(byte[] b, params (int At, byte Value)[] changes)
    {
        foreach (var (at, value) in changes) b[at] = value;
        return Fix(b);
    }

    /// <summary>A valid base block followed by one extension that starts with these bytes.</summary>
    static byte[] Extension(params byte[] start)
    {
        var b = new byte[256];
        Samples.Office.AsSpan(0, 128).CopyTo(b);
        start.CopyTo(b, 128);
        return Fix(b);
    }

    static byte[] Cta(params byte[] blocks) => Extension([0x02, 3, (byte)(4 + blocks.Length), 0, .. blocks]);

    static byte[] DisplayId(byte version, params byte[] blocks) => Extension([0x70, version, (byte)blocks.Length, 0, 0, .. blocks]);

    [Fact]
    public void Office_monitor()
    {
        var e = Edid.Parse(Samples.Office)!;
        Assert.Equal(("DEL", 0xD069, "DELL U2715H", "TEST123", "1.3"), (e.Manufacturer, e.ProductCode, e.Model, e.Serial, e.Version));
        Assert.Equal((2014, 38, false), (e.Year, e.Week, e.IsModelYear));
        Assert.Equal((597.0, 336.0), e.SizeMm);
        Assert.Equal((2560, 1440), e.Native);
        Assert.Equal((56, 86), e.Range);
        Assert.Equal(27.0, e.Inches!.Value, 1);
        Assert.Equal(2.2, e.Gamma);
        Assert.InRange(e.Primaries![3].X, 0.31, 0.32);
        Assert.Null(e.Variable);
        Assert.Null(e.Peak);
        Assert.Empty(e.HdrFormats);
    }

    [Fact]
    public void Gaming_monitor_with_hdr_and_freesync()
    {
        var e = Edid.Parse(Samples.Oled)!;
        Assert.Equal(("AUS", "PG32UCDM"), (e.Manufacturer, e.Model));
        Assert.Equal((3840, 2160), e.Native);
        Assert.Equal((48, 240), e.Range);
        Assert.Equal((48, 240), e.Variable);
        Assert.Contains("FreeSync", e.VariableKinds);
        Assert.Contains("HDR10", e.HdrFormats);
    }

    [Fact]
    public void Laptop_panel_with_displayid_2()
    {
        var e = Edid.Parse(Samples.Laptop)!;
        Assert.Equal(("BOE", 2022, 29), (e.Manufacturer, e.Year, e.Week));
        Assert.Null(e.Serial);
        Assert.Equal((2560, 1600), e.Native);
        Assert.Equal((60, 240), e.Variable);
    }

    [Fact]
    public void Limits_above_255_hz_and_model_year()
    {
        // The range descriptor of this sample is found by its tag.
        var b = Samples.Oled;
        int at = Enumerable.Range(0, 4).Select(i => 54 + 18 * i).First(i => b[i] == 0 && b[i + 1] == 0 && b[i + 3] == 0xFD);
        var e = Edid.Parse(With(b, (at + 4, 2), (at + 5, 48), (at + 6, 105), (16, 255)))!;
        Assert.Equal((48, 360), e.Range);
        Assert.True(e.IsModelYear);
        Assert.Null(e.Week);
    }

    [Fact]
    public void Hdr_block_of_cta_861()
    {
        // PQ and HLG; 1000, 400 and about 0.05 cd/m²
        var e = Edid.Parse(Cta(0xE6, 6, 0x0C, 1, 138, 96, 18))!;
        Assert.Equal(["HDR10", "HLG"], e.HdrFormats);
        Assert.InRange(e.Peak!.Value, 990, 1000);
        Assert.Equal(400, e.FullFrame!.Value, 3);
        Assert.InRange(e.Minimum!.Value, 0.04, 0.06);

        // The optional brightness bytes may be missing, and 0 means not given.
        var none = Edid.Parse(Cta(0xE4, 6, 0x04, 1, 0))!;
        Assert.Equal(["HDR10"], none.HdrFormats);
        Assert.Null(none.Peak);
        Assert.Null(none.Minimum);
    }

    [Fact]
    public void Hdmi_and_dynamic_hdr_blocks_of_cta_861()
    {
        // HDMI Forum block: 48 to 144 Hz. The upper two bits of the maximum share a byte with the minimum.
        Assert.Equal((48, 144), Edid.Parse(Cta(0x6A, 0xD8, 0x5D, 0xC4, 1, 120, 0, 0, 0, 48, 144))!.Variable);
        Assert.Equal((48, 360), Edid.Parse(Cta(0x6A, 0xD8, 0x5D, 0xC4, 1, 120, 0, 0, 0, 48 | 0x40, 104))!.Variable);
        Assert.Equal(["Dolby Vision", "HDR10+"], Edid.Parse(Cta(0xE5, 1, 0x46, 0xD0, 0, 0, 0xE5, 1, 0x8B, 0x84, 0x90, 1))!.HdrFormats);
    }

    [Fact]
    public void Panel_and_adaptive_sync_of_displayid()
    {
        // 1.3 display parameters in tenths of a millimetre
        var old = Edid.Parse(DisplayId(0x13, 0x01, 0, 12, 0x70, 0x17, 0xA0, 0x0F, 0x00, 0x14, 0xA0, 0x05, 0, 0, 0, 0))!;
        Assert.Equal((600.0, 400.0), old.SizeMm);
        Assert.Equal((5120, 1440), old.Native);
        // 2.0 adaptive sync: 40 to 165 Hz, the maximum is stored minus one
        var sync = Edid.Parse(DisplayId(0x20, 0x2B, 0, 6, 0, 0, 40, 164, 0, 0))!;
        Assert.Equal((40, 165), sync.Variable);
        Assert.Equal(["Adaptive-Sync"], sync.VariableKinds);
    }

    [Fact]
    public void Broken_data_is_never_half_believed()
    {
        Assert.Null(Edid.Parse(null));
        Assert.Null(Edid.Parse([]));
        Assert.Null(Edid.Parse(Samples.Office[..127]));
        var b = Samples.Office; b[60] ^= 1;
        Assert.Null(Edid.Parse(b));
        b = Fix(b); b[0] = 1;
        Assert.Null(Edid.Parse(b));

        // Only the damaged extension is ignored, and so is one that is cut off.
        b = Samples.Oled; b[140] ^= 1;
        Assert.Empty(Edid.Parse(b)!.HdrFormats);
        Assert.Equal("PG32UCDM", Edid.Parse(b)!.Model);
        Assert.Empty(Edid.Parse(Samples.Oled[..200])!.HdrFormats);
        // A block that claims to be longer than its container
        Assert.Null(Edid.Parse(Cta(0x7F, 0x1A, 0, 0, 1, 1, 48, 144))!.Variable);
        Assert.Null(Edid.Parse(DisplayId(0x20, 0x2B, 0, 200, 0, 0, 40, 164, 0, 0))!.Variable);
    }

    [Fact]
    public void Random_damage_never_throws()
    {
        var r = new Random(7);
        foreach (var sample in new[] { Samples.Oled, Samples.Laptop, Samples.Office })
            for (int n = 0; n < 20_000; n++)
            {
                var b = (byte[])sample.Clone();
                for (int i = r.Next(1, 12); i > 0; i--) b[r.Next(8, b.Length)] = (byte)r.Next(256);
                var e = Edid.Parse(Fix(b));
                Assert.NotNull(e);
                Assert.True(e.Range is not { } v || v.Min <= v.Max);
                Assert.True(e.Variable is not { } w || w.Min < w.Max);
                Assert.True(e.Inches is null or > 0);
            }
    }
}
