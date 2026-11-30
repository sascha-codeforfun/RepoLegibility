using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AccessibleDocWriter.Core.Pdf;

namespace AccessibleDocWriter.Core.Fonts;

/// <summary>
/// One font file, read for laying text out and for embedding: which glyph draws a character, how
/// wide it is, how tall a line is, and the file reduced to the glyphs a document used. Plain
/// reading of the TrueType / OpenType tables (head, hhea, maxp, hmtx, cmap, OS/2, name, loca, glyf);
/// nothing of the system's text machinery is asked. A character is one glyph: the font's own
/// substitutions (ligatures) and pair adjustments (kerning) are not applied, on purpose — a
/// document that reports ligature characters must not draw ligatures of its own.
/// </summary>
public sealed class FontFace
{
    private readonly byte[] data;
    private readonly Dictionary<string, (int Offset, int Length)> tables = new(StringComparer.Ordinal);
    private readonly int hMetrics;
    private readonly int hmtx;
    private readonly int locaFormat;
    private readonly Dictionary<int, ushort> glyphOf = new();

    public string Path { get; }
    public string Family { get; }
    public string PostScriptName { get; }
    public bool Bold { get; }
    public bool Italic { get; }

    /// <summary>True for CFF outlines (.otf): embedded whole, since only TrueType outlines are reduced here.</summary>
    public bool IsCff { get; }
    public int UnitsPerEm { get; }
    public int GlyphCount { get; }

    /// <summary>Ascent, descent (positive, below the baseline) and extra line gap, in font units.</summary>
    public int Ascent { get; }
    public int Descent { get; }
    public int LineGap { get; }
    public int CapHeight { get; }

    /// <summary>False when the font's licence bits forbid embedding (OS/2 fsType: restricted, or bitmaps only).</summary>
    public bool MayEmbed { get; }

    private FontFace(string path, byte[] data)
    {
        Path = path;
        this.data = data;
        if (data.Length < 12)
        {
            throw new FormatException("the file is too short to be a font.");
        }

        uint version = U32(0);
        IsCff = version == 0x4F54544F; // 'OTTO'
        if (!IsCff && version != 0x00010000 && version != 0x74727565)
        {
            throw new FormatException("the file is not a single TrueType or OpenType font.");
        }

        int count = U16(4);
        for (int i = 0; i < count; i++)
        {
            int rec = 12 + i * 16;
            Need(rec, 16);
            int offset = checked((int)U32(rec + 8)), length = checked((int)U32(rec + 12));
            Need(offset, length);
            tables[Encoding.ASCII.GetString(data, rec, 4)] = (offset, length);
        }

        int head = Table("head", 54);
        UnitsPerEm = U16(head + 18);
        if (UnitsPerEm == 0)
        {
            throw new FormatException("the font's head table has unitsPerEm = 0.");
        }

        int macStyle = U16(head + 44);
        Bold = (macStyle & 1) != 0;
        Italic = (macStyle & 2) != 0;
        locaFormat = S16(head + 50);
        GlyphCount = U16(Table("maxp", 6) + 4);

        int hhea = Table("hhea", 36);
        Ascent = S16(hhea + 4);
        Descent = -S16(hhea + 6);
        LineGap = Math.Max(0, (int)S16(hhea + 8));
        hMetrics = U16(hhea + 34);
        hmtx = Table("hmtx", hMetrics * 4);

        MayEmbed = true;
        CapHeight = (int)Math.Round(Ascent * 0.72);
        if (tables.TryGetValue("OS/2", out var os2) && os2.Length >= 10)
        {
            int fsType = U16(os2.Offset + 8);
            MayEmbed = (fsType & 0x0002) == 0 && (fsType & 0x0200) == 0;
            if (U16(os2.Offset) >= 2 && os2.Length >= 90 && S16(os2.Offset + 88) > 0)
            {
                CapHeight = S16(os2.Offset + 88);
            }
        }

        Family = Name(1) ?? System.IO.Path.GetFileNameWithoutExtension(path);
        PostScriptName = Clean(Name(6) ?? Family + (Bold ? "-Bold" : string.Empty));
        ReadCharacterMap();
    }

    /// <summary>Reads a font file; throws <see cref="FormatException"/> with the reason when it cannot be used.</summary>
    public static FontFace Load(string path) => new(path, File.ReadAllBytes(path));

    /// <summary>For tests: a font from bytes.</summary>
    public static FontFace FromBytes(byte[] program, string name = "memory") => new(name, program);

    /// <summary>The glyph that draws a character, or 0 (the font's "missing" box) when it has none.</summary>
    public ushort GlyphOf(int codePoint) => glyphOf.GetValueOrDefault(codePoint);

    public bool Has(int codePoint) => glyphOf.ContainsKey(codePoint);

    /// <summary>A glyph's advance in thousandths of the font size, rounded as the PDF's width table has it.</summary>
    public int AdvanceOf(ushort glyph)
    {
        int index = Math.Min(glyph, hMetrics - 1);
        return hMetrics == 0 ? 0 : (int)Math.Round(U16(hmtx + index * 4) * 1000.0 / UnitsPerEm);
    }

    // ── Names ────────────────────────────────────────────────────────────────

    /// <summary>A name-table entry in English (Windows platform first, then Macintosh Roman), or null.</summary>
    private string? Name(int id)
    {
        if (!tables.TryGetValue("name", out var name) || name.Length < 6)
        {
            return null;
        }

        int count = U16(name.Offset + 2), strings = name.Offset + U16(name.Offset + 4);
        string? fallback = null;
        for (int i = 0; i < count; i++)
        {
            int rec = name.Offset + 6 + i * 12;
            if (rec + 12 > name.Offset + name.Length || U16(rec + 6) != id)
            {
                continue;
            }

            int platform = U16(rec), language = U16(rec + 4), length = U16(rec + 8), at = strings + U16(rec + 10);
            if (at + length > data.Length || length == 0)
            {
                continue;
            }

            if (platform == 3)
            {
                var text = Encoding.BigEndianUnicode.GetString(data, at, length & ~1);
                if (language == 0x0409)
                {
                    return text;
                }

                fallback ??= text;
            }
            else if (platform == 1 && language == 0)
            {
                fallback ??= Encoding.Latin1.GetString(data, at, length);
            }
        }

        return fallback;
    }

    private static string Clean(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name)
        {
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-')
            {
                sb.Append(c);
            }
        }

        return sb.Length > 0 ? sb.ToString() : "Font";
    }

    // ── Characters to glyphs ─────────────────────────────────────────────────

    private void ReadCharacterMap()
    {
        if (!tables.TryGetValue("cmap", out var cmap) || cmap.Length < 4)
        {
            throw new FormatException("the font has no character map.");
        }

        // The full Unicode map where the font has one (format 12), else the basic one (format 4).
        int best = -1, bestRank = 0;
        int count = U16(cmap.Offset + 2);
        for (int i = 0; i < count; i++)
        {
            int rec = cmap.Offset + 4 + i * 8;
            Need(rec, 8);
            int platform = U16(rec), encoding = U16(rec + 2), sub = cmap.Offset + checked((int)U32(rec + 4));
            Need(sub, 4);
            int format = U16(sub);
            int rank = (platform, encoding, format) switch
            {
                (3, 10, 12) => 6,
                (0, _, 12) => 5,
                (3, 1, 4) => 4,
                (0, _, 4) => 3,
                _ => 0,
            };
            if (rank > bestRank)
            {
                bestRank = rank;
                best = sub;
            }
        }

        if (best < 0)
        {
            throw new FormatException("the font has no Unicode character map this reader knows (format 4 or 12).");
        }

        if (U16(best) == 12)
        {
            Need(best, 16);
            uint groups = U32(best + 12);
            for (uint g = 0; g < groups; g++)
            {
                int rec = best + 16 + checked((int)(g * 12));
                Need(rec, 12);
                uint start = U32(rec), end = U32(rec + 4), glyph = U32(rec + 8);
                for (uint c = start; c <= end && c <= 0x10FFFF; c++)
                {
                    uint id = glyph + (c - start);
                    if (id != 0 && id < GlyphCount)
                    {
                        glyphOf[(int)c] = (ushort)id;
                    }
                }
            }

            return;
        }

        int segments = U16(best + 6) / 2;
        int ends = best + 14, starts = ends + segments * 2 + 2, deltas = starts + segments * 2, offsets = deltas + segments * 2;
        Need(offsets, segments * 2);
        for (int s = 0; s < segments; s++)
        {
            int end = U16(ends + s * 2), start = U16(starts + s * 2), delta = S16(deltas + s * 2), rangeOffset = U16(offsets + s * 2);
            for (int c = start; c <= end && c != 0xFFFF; c++)
            {
                int id;
                if (rangeOffset == 0)
                {
                    id = (c + delta) & 0xFFFF;
                }
                else
                {
                    int at = offsets + s * 2 + rangeOffset + (c - start) * 2;
                    if (at + 2 > data.Length)
                    {
                        continue;
                    }

                    id = U16(at);
                    if (id != 0)
                    {
                        id = (id + delta) & 0xFFFF;
                    }
                }

                if (id != 0 && id < GlyphCount)
                {
                    glyphOf[c] = (ushort)id;
                }
            }
        }
    }

    // ── Embedding ────────────────────────────────────────────────────────────

    /// <summary>
    /// The font program to embed for a document that used <paramref name="glyphs"/>: every glyph keeps
    /// its number (the PDF addresses glyphs by number), the outlines of unused ones are left out.
    /// Parts a glyph is composed of are kept with it. CFF outlines are returned whole.
    /// </summary>
    public (byte[] Program, bool IsSubset) ProgramFor(IEnumerable<ushort> glyphs)
    {
        if (IsCff || !tables.ContainsKey("glyf") || !tables.ContainsKey("loca"))
        {
            return (SfntTables.KeepForPdf(data), false);
        }

        var keep = new SortedSet<ushort> { 0 };
        var pending = new Stack<ushort>(glyphs);
        while (pending.Count > 0)
        {
            ushort glyph = pending.Pop();
            if (glyph >= GlyphCount || !keep.Add(glyph) && glyph != 0)
            {
                continue;
            }

            foreach (var part in PartsOf(glyph))
            {
                if (!keep.Contains(part))
                {
                    pending.Push(part);
                }
            }
        }

        foreach (var part in PartsOf(0))
        {
            keep.Add(part);
        }

        // glyf with the kept outlines only, and loca (long form) pointing into it.
        var glyf = new MemoryStream();
        var loca = new byte[(GlyphCount + 1) * 4];
        for (int g = 0; g < GlyphCount; g++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(g * 4), (uint)glyf.Length);
            if (keep.Contains((ushort)g))
            {
                var (offset, length) = Outline((ushort)g);
                glyf.Write(data, offset, length);
                while (glyf.Length % 4 != 0)
                {
                    glyf.WriteByte(0);
                }
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(GlyphCount * 4), (uint)glyf.Length);

        var head = data.AsSpan(tables["head"].Offset, tables["head"].Length).ToArray();
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), 1); // loca in its long form
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0); // checkSumAdjustment, set by Assemble

        var parts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = head,
            ["glyf"] = glyf.ToArray(),
            ["loca"] = loca,
        };
        foreach (var tag in new[] { "hhea", "maxp", "hmtx", "cvt ", "fpgm", "prep" })
        {
            if (tables.TryGetValue(tag, out var t))
            {
                parts[tag] = data.AsSpan(t.Offset, t.Length).ToArray();
            }
        }

        return (Assemble(parts), true);
    }

    /// <summary>Where a glyph's outline lies in the file; length 0 for a glyph without one (a space).</summary>
    private (int Offset, int Length) Outline(ushort glyph)
    {
        var loca = tables["loca"];
        var glyf = tables["glyf"];
        long from, to;
        if (locaFormat == 0)
        {
            Need(loca.Offset + glyph * 2, 4);
            from = U16(loca.Offset + glyph * 2) * 2L;
            to = U16(loca.Offset + glyph * 2 + 2) * 2L;
        }
        else
        {
            Need(loca.Offset + glyph * 4, 8);
            from = U32(loca.Offset + glyph * 4);
            to = U32(loca.Offset + glyph * 4 + 4);
        }

        return to <= from || to > glyf.Length ? (glyf.Offset, 0) : (glyf.Offset + (int)from, (int)(to - from));
    }

    /// <summary>The glyphs a composite glyph is put together from (an accented letter: the letter and the accent).</summary>
    private List<ushort> PartsOf(ushort glyph)
    {
        var parts = new List<ushort>();
        var (offset, length) = Outline(glyph);
        if (length < 10 || S16(offset) >= 0)
        {
            return parts; // no outline, or a simple one
        }

        int at = offset + 10, end = offset + length;
        while (at + 4 <= end)
        {
            int flags = U16(at);
            parts.Add((ushort)U16(at + 2));
            at += 4 + ((flags & 0x0001) != 0 ? 4 : 2); // the two arguments, as words or bytes
            at += (flags & 0x0008) != 0 ? 2 : (flags & 0x0040) != 0 ? 4 : (flags & 0x0080) != 0 ? 8 : 0; // a scale, if any
            if ((flags & 0x0020) == 0)
            {
                break; // no more components
            }
        }

        return parts;
    }

    /// <summary>A font file from its tables: directory, padded tables, checksums.</summary>
    private static byte[] Assemble(SortedDictionary<string, byte[]> parts)
    {
        static int Padded(int length) => (length + 3) & ~3;
        int directory = 12 + parts.Count * 16;
        var result = new byte[directory + parts.Values.Sum(p => Padded(p.Length))];
        BinaryPrimitives.WriteUInt32BigEndian(result, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)parts.Count);
        int power = 1, log = 0;
        while (power * 2 <= parts.Count)
        {
            power *= 2;
            log++;
        }

        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), (ushort)(power * 16));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(8), (ushort)log);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)(parts.Count * 16 - power * 16));

        int at = directory, record = 12, headAt = -1;
        foreach (var (tag, bytes) in parts)
        {
            bytes.CopyTo(result.AsSpan(at));
            if (tag == "head")
            {
                headAt = at;
            }

            Encoding.ASCII.GetBytes(tag).CopyTo(result.AsSpan(record));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(record + 4), SfntTables.Checksum(result.AsSpan(at, Padded(bytes.Length))));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(record + 8), (uint)at);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(record + 12), (uint)bytes.Length);
            at += Padded(bytes.Length);
            record += 16;
        }

        if (headAt >= 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(headAt + 8), unchecked(0xB1B0AFBAu - SfntTables.Checksum(result)));
        }

        return result;
    }

    // ── Reading ──────────────────────────────────────────────────────────────

    private int Table(string tag, int minLength)
    {
        if (!tables.TryGetValue(tag, out var t))
        {
            throw new FormatException($"the font has no '{tag}' table.");
        }

        if (t.Length < minLength)
        {
            throw new FormatException($"the font's '{tag}' table is too short.");
        }

        return t.Offset;
    }

    private void Need(int offset, int length)
    {
        if (offset < 0 || length < 0 || (long)offset + length > data.Length)
        {
            throw new FormatException("the font file is truncated or corrupt.");
        }
    }

    private int U16(int o) { Need(o, 2); return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(o)); }
    private short S16(int o) { Need(o, 2); return BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(o)); }
    private uint U32(int o) { Need(o, 4); return BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(o)); }
}
