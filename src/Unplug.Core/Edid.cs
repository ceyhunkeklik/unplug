using System.Buffers.Binary;
using System.Text;

namespace Unplug;

/// <summary>
/// What a monitor says about itself: EDID base block, CTA-861 and DisplayID extensions.
/// Anything missing, truncated or with a wrong checksum stays null instead of being guessed.
/// </summary>
public sealed class Edid
{
    public string Manufacturer { get; private set; } = "";
    public int ProductCode { get; private set; }
    public string? Model { get; private set; }
    public string? Serial { get; private set; }
    public int? Week { get; private set; }
    public int? Year { get; private set; }
    public bool IsModelYear { get; private set; }
    public string Version { get; private set; } = "";
    public (double W, double H)? SizeMm { get; private set; }
    public (int W, int H)? Native { get; private set; }
    public double? Gamma { get; private set; }
    /// <summary>Red, green, blue, white as CIE x, y.</summary>
    public (double X, double Y)[]? Primaries { get; private set; }
    public List<string> HdrFormats { get; } = [];
    public double? Peak { get; private set; }
    public double? FullFrame { get; private set; }
    public double? Minimum { get; private set; }
    public (int Min, int Max)? Range { get; private set; }
    public (int Min, int Max)? Variable { get; private set; }
    public List<string> VariableKinds { get; } = [];

    public double? Inches => SizeMm is { } s ? Math.Sqrt(s.W * s.W + s.H * s.H) / 25.4 : null;

    static ushort U16(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b[at..]);

    static bool ChecksumOk(ReadOnlySpan<byte> block)
    {
        byte sum = 0;
        foreach (var b in block) sum += b;
        return sum == 0;
    }

    public static Edid? Parse(byte[]? data)
    {
        if (data is not { Length: >= 128 } || !data.AsSpan(0, 8).SequenceEqual<byte>([0, 255, 255, 255, 255, 255, 255, 0]) || !ChecksumOk(data.AsSpan(0, 128))) return null;
        var e = new Edid();
        e.Base(data.AsSpan(0, 128));
        for (int at = 128; at + 128 <= data.Length; at += 128)
        {
            var block = data.AsSpan(at, 128);
            if (!ChecksumOk(block)) continue;
            if (block[0] == 0x02) e.Cta(block);
            else if (block[0] == 0x70) e.DisplayId(block);
        }
        return e;
    }

    void Base(ReadOnlySpan<byte> b)
    {
        int id = b[8] << 8 | b[9];
        Manufacturer = string.Concat(new[] { id >> 10, id >> 5, id }.Select(c => (c & 31) is >= 1 and <= 26 and var l ? (char)('A' + l - 1) : '?'));
        ProductCode = U16(b, 10);
        if (BinaryPrimitives.ReadUInt32LittleEndian(b[12..]) is not (0 or 0x01010101) and var serial) Serial = serial.ToString();
        if (b[17] != 0) Year = 1990 + b[17];
        IsModelYear = b[16] == 255;
        if (b[16] is >= 1 and <= 54) Week = b[16];
        Version = $"{b[18]}.{b[19]}";
        if (b[21] != 0 && b[22] != 0) SizeMm = (b[21] * 10, b[22] * 10);
        if (b[23] != 255) Gamma = (b[23] + 100) / 100.0;

        double C(int high, int low, int shift, ReadOnlySpan<byte> s) => (s[high] << 2 | s[low] >> shift & 3) / 1024.0;
        (double, double)[] p = [(C(27, 25, 6, b), C(28, 25, 4, b)), (C(29, 25, 2, b), C(30, 25, 0, b)), (C(31, 26, 6, b), C(32, 26, 4, b)), (C(33, 26, 2, b), C(34, 26, 0, b))];
        if (p.All(x => x is { Item1: > 0, Item2: > 0 })) Primaries = p;

        string? name = null, other = null;
        for (int at = 54; at < 126; at += 18)
        {
            var d = b.Slice(at, 18);
            if (d[0] != 0 || d[1] != 0)
            {
                if (at != 54) continue;
                // The first timing is the preferred one and carries the exact panel size.
                Native = (d[2] | (d[4] & 0xF0) << 4, d[5] | (d[7] & 0xF0) << 4);
                if (d[17] >> 7 != 0) Native = (Native.Value.W, Native.Value.H * 2);
                int w = d[12] | (d[14] & 0xF0) << 4, h = d[13] | (d[14] & 0x0F) << 8;
                if (w > 0 && h > 0) SizeMm = (w, h);
                continue;
            }
            switch (d[3])
            {
                case 0xFC: name += Text(d[5..]); break;
                case 0xFE: other = other is null ? Text(d[5..]) : $"{other} {Text(d[5..])}"; break;
                case 0xFF when Text(d[5..]) is { Length: > 0 } s: Serial = s; break;
                case 0xFD:
                    int min = d[5] + ((d[4] & 3) == 3 ? 255 : 0), max = d[6] + ((d[4] & 2) != 0 ? 255 : 0);
                    if (min > 0 && max >= min) Range = (min, max);
                    break;
            }
        }
        Model = (string.IsNullOrWhiteSpace(name) ? other : name)?.Trim() is { Length: > 0 } m ? m : null;
    }

    static string Text(ReadOnlySpan<byte> b)
    {
        int end = b.IndexOf((byte)0x0A);
        var s = Encoding.Latin1.GetString(end < 0 ? b : b[..end]);
        return string.Concat(s.Where(c => c is >= ' ' and not '\x7F')).Trim();
    }

    void Cta(ReadOnlySpan<byte> b)
    {
        // The timings start at b[2]; the data blocks are everything before them. 0 means there are neither.
        if (b[1] >= 3 && b[2] is > 4 and <= 127) CtaBlocks(b[4..b[2]]);
    }

    void CtaBlocks(ReadOnlySpan<byte> b)
    {
        for (int at = 0, len; at < b.Length; at += len + 1)
        {
            len = b[at] & 31;
            if (at + 1 + len > b.Length) return;
            var d = b.Slice(at + 1, len);
            int tag = b[at] >> 5;
            if (tag == 3 && len >= 3) Vendor(d);
            else if (tag == 7 && len >= 1)
            {
                if (d[0] == 1 && len >= 4) VendorVideo(d[1..]);
                else if (d[0] == 6 && len >= 3) StaticHdr(d);
                else if (d[0] == 0x79) HdmiForum(d);
            }
        }
    }

    void Vendor(ReadOnlySpan<byte> d)
    {
        int oui = d[0] | d[1] << 8 | d[2] << 16;
        if (oui == 0x00001A && d.Length >= 7) AddVariable(d[5], d[6], "FreeSync");
        else if (oui == 0xC45DD8) HdmiForum(d);
    }

    void HdmiForum(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 10) AddVariable(d[8] & 63, (d[8] & 0xC0) << 2 | d[9], "HDMI VRR");
    }

    void VendorVideo(ReadOnlySpan<byte> d)
    {
        int oui = d[0] | d[1] << 8 | d[2] << 16;
        if (oui == 0x00D046) AddHdr("Dolby Vision");
        else if (oui == 0x90848B) AddHdr("HDR10+");
    }

    void StaticHdr(ReadOnlySpan<byte> d)
    {
        if ((d[1] & 4) != 0) AddHdr("HDR10");
        if ((d[1] & 8) != 0) AddHdr("HLG");
        static double Level(byte v) => 50 * Math.Pow(2, v / 32.0);
        if (d.Length >= 4 && d[3] != 0) Peak = Level(d[3]);
        if (d.Length >= 5 && d[4] != 0) FullFrame = Level(d[4]);
        if (d.Length >= 6 && Peak is { } peak) Minimum = peak * Math.Pow(d[5] / 255.0, 2) / 100;
    }

    void AddHdr(string name) { if (!HdrFormats.Contains(name)) HdrFormats.Add(name); }

    void AddVariable(int min, int max, string kind)
    {
        if (min <= 0 || max <= min) return;
        Variable = Variable is { } v ? (Math.Min(v.Min, min), Math.Max(v.Max, max)) : (min, max);
        if (!VariableKinds.Contains(kind)) VariableKinds.Add(kind);
    }

    void DisplayId(ReadOnlySpan<byte> b)
    {
        bool v2 = b[1] >> 4 == 2;
        int end = Math.Min(5 + b[2], 126);
        for (int at = 5, len; at + 3 <= end; at += 3 + len)
        {
            int tag = b[at], revision = b[at + 1];
            len = b[at + 2];
            if (tag == 0 && len == 0 || at + 3 + len > end) return;
            var d = b.Slice(at + 3, len);
            switch (tag)
            {
                case 0x81: CtaBlocks(d); break;
                case 0x01 when !v2 && len >= 8: Panel(d, 0.1); break;
                case 0x21 when v2 && len >= 8:
                    Panel(d, (revision & 0x80) != 0 ? 1 : 0.1);
                    if (len >= 27)
                    {
                        FullFrame ??= Light(d, 21);
                        Peak ??= Light(d, 23);
                        Minimum ??= Light(d, 25);
                    }
                    if (len >= 29 && d[28] != 255) Gamma ??= (d[28] + 100) / 100.0;
                    break;
                case 0x09 when !v2 && len >= 12 && d[10] > 0 && d[11] >= d[10]: Range ??= (d[10], d[11]); break;
                case 0x25 when v2 && len >= 9:
                    int max = d[7] | ((revision & 7) >= 1 ? (d[8] & 3) << 8 : 0);
                    if (d[6] == 0 || max < d[6]) break;
                    Range ??= (d[6], max);
                    if ((d[8] & 0x80) != 0) AddVariable(d[6], max, "DisplayID");
                    break;
                case 0x2B when v2:
                    int size = 6 + (revision >> 4 & 7);
                    for (int i = 0; i + size <= len; i += size) AddVariable(d[i + 2], (d[i + 3] | (d[i + 4] & 3) << 8) + 1, "Adaptive-Sync");
                    break;
            }
        }
    }

    void Panel(ReadOnlySpan<byte> d, double unit)
    {
        if (U16(d, 0) is > 0 and var w && U16(d, 2) is > 0 and var h) SizeMm = (w * unit, h * unit);
        if (U16(d, 4) is > 0 and < 0xFFFF and var x && U16(d, 6) is > 0 and < 0xFFFF and var y) Native = (x, y);
    }

    static double? Light(ReadOnlySpan<byte> d, int at) => (double)BitConverter.UInt16BitsToHalf(U16(d, at)) is > 0 and < 65505 and var v ? v : null;
}
