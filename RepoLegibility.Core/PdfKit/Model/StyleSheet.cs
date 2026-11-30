using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AccessibleDocWriter.Core.Model;

/// <summary>How one kind of block is set: the entry of a style sheet, like a CSS rule for an element.</summary>
public sealed class TextStyle
{
    /// <summary>The font family; null takes the style sheet's font.</summary>
    public string? Font { get; set; }

    /// <summary>Size in points.</summary>
    public double Size { get; set; } = 11;

    public bool Bold { get; set; }

    public bool Italic { get; set; }

    /// <summary>"#RRGGBB".</summary>
    public string Color { get; set; } = StyleSheet.Ink;

    /// <summary>Space above and below, in points. Between two blocks the larger of the two counts.</summary>
    public double SpaceBefore { get; set; }

    public double SpaceAfter { get; set; } = 6;

    /// <summary>The line's height as a multiple of the size.</summary>
    public double LineHeight { get; set; } = 1.3;

    public TextStyle Clone() => (TextStyle)MemberwiseClone();
}

/// <summary>How list levels are marked.</summary>
public enum BulletMark
{
    Disc,
    Circle,
    Square,
}

public enum NumberMark
{
    Decimal,
    LowerLatin,
    UpperLatin,
    LowerRoman,
    UpperRoman,
}

/// <summary>
/// The look of a document, set up once and reused: one entry per kind of block, the page, the
/// lists' marks. It says nothing about structure; structure is the blocks' kinds.
/// </summary>
public sealed class StyleSheet
{
    /// <summary>The soft black the documents are set in.</summary>
    public const string Ink = "#1A1A1A";

    /// <summary>The quieter grey of the footer; still far above the contrast a reader needs.</summary>
    public const string Muted = "#555B66";

    public string Name { get; set; } = "Default";

    /// <summary>The font family of everything that names no other.</summary>
    public string Font { get; set; } = "Segoe UI";

    /// <summary>"A4" or "Letter".</summary>
    public string Paper { get; set; } = "A4";

    /// <summary>Page margins in millimetres.</summary>
    public double MarginTop { get; set; } = 25;

    public double MarginBottom { get; set; } = 25;

    public double MarginLeft { get; set; } = 25;

    public double MarginRight { get; set; } = 25;

    public TextStyle Paragraph { get; set; } = new() { Size = 11, SpaceAfter = 8 };

    /// <summary>Heading 1 to heading 6, in that order.</summary>
    public List<TextStyle> Headings { get; set; } =
    [
        new() { Size = 22, Bold = true, SpaceBefore = 0, SpaceAfter = 10, LineHeight = 1.2 },
        new() { Size = 17, Bold = true, SpaceBefore = 16, SpaceAfter = 6, LineHeight = 1.2 },
        new() { Size = 14, Bold = true, SpaceBefore = 14, SpaceAfter = 4, LineHeight = 1.2 },
        new() { Size = 12, Bold = true, SpaceBefore = 12, SpaceAfter = 4, LineHeight = 1.25 },
        new() { Size = 11, Bold = true, SpaceBefore = 10, SpaceAfter = 2, LineHeight = 1.3 },
        new() { Size = 11, Bold = true, Italic = true, SpaceBefore = 10, SpaceAfter = 2, LineHeight = 1.3 },
    ];

    /// <summary>The text of bulleted and numbered items.</summary>
    public TextStyle ListItem { get; set; } = new() { Size = 11, SpaceAfter = 3 };

    public TextStyle Term { get; set; } = new() { Size = 11, Bold = true, SpaceBefore = 4, SpaceAfter = 1 };

    public TextStyle Definition { get; set; } = new() { Size = 11, SpaceAfter = 6 };

    public TextStyle Footer { get; set; } = new() { Size = 9, Color = Muted, SpaceAfter = 0 };

    /// <summary>The cells of a table's header row and header column.</summary>
    public TextStyle TableHeader { get; set; } = new() { Bold = true, SpaceBefore = 0, SpaceAfter = 0 };

    /// <summary>The other cells of a table. Its space before and after is the table's.</summary>
    public TextStyle TableCell { get; set; } = new() { SpaceBefore = 6, SpaceAfter = 10 };

    /// <summary>What a table's caption looks like, above the table.</summary>
    public TextStyle TableCaption { get; set; } = new() { Italic = true, SpaceBefore = 6, SpaceAfter = 3 };

    /// <summary>The colour behind the header cells of a table, and behind its other cells.</summary>
    public string TableHeaderBackground { get; set; } = "#E3EAF2";

    public string TableCellBackground { get; set; } = "#FFFFFF";

    /// <summary>The text of footnotes, at the bottom of the page they belong to.</summary>
    public TextStyle Footnote { get; set; } = new() { Size = 9, SpaceAfter = 2 };

    /// <summary>How far each list level is set in, in points.</summary>
    public double ListIndent { get; set; } = 18;

    /// <summary>How far a definition is set in under its term, in points.</summary>
    public double DefinitionIndent { get; set; } = 18;

    /// <summary>The marks of list levels 1 to 3.</summary>
    public List<BulletMark> Bullets { get; set; } = [BulletMark.Disc, BulletMark.Circle, BulletMark.Square];

    public List<NumberMark> Numbers { get; set; } = [NumberMark.Decimal, NumberMark.LowerLatin, NumberMark.LowerRoman];

    /// <summary>Links are underlined as well, so colour is never the only sign.</summary>
    public string LinkColor { get; set; } = "#1A4FA0";

    /// <summary>The height of the header's pictures in millimetres.</summary>
    public double HeaderImageHeight { get; set; } = 12;

    [JsonIgnore]
    public double PageWidthPt => Paper == "Letter" ? 612 : 595.276;

    [JsonIgnore]
    public double PageHeightPt => Paper == "Letter" ? 792 : 841.89;

    public TextStyle Heading(int level) => Headings[Math.Clamp(level, 1, 6) - 1];

    /// <summary>The style of a kind of block.</summary>
    public TextStyle For(BlockKind kind, int level = 1) => kind switch
    {
        BlockKind.Heading => Heading(level),
        BlockKind.BulletItem or BlockKind.NumberItem => ListItem,
        BlockKind.Term => Term,
        BlockKind.Definition => Definition,
        _ => Paragraph,
    };

    public string FontOf(TextStyle style) => string.IsNullOrWhiteSpace(style.Font) ? Font : style.Font!;

    public BulletMark BulletAt(int level) => Bullets.Count == 0 ? BulletMark.Disc : Bullets[Math.Clamp(level, 1, Bullets.Count) - 1];

    public NumberMark NumberAt(int level) => Numbers.Count == 0 ? NumberMark.Decimal : Numbers[Math.Clamp(level, 1, Numbers.Count) - 1];

    /// <summary>Every text style with the name it goes by in the app, in the order they are shown.</summary>
    public IEnumerable<(string Name, TextStyle Style)> Entries()
    {
        for (int i = 0; i < Headings.Count && i < 6; i++)
        {
            yield return ("Heading " + (i + 1).ToString(CultureInfo.InvariantCulture), Headings[i]);
        }

        yield return ("Paragraph", Paragraph);
        yield return ("List item", ListItem);
        yield return ("Term", Term);
        yield return ("Definition", Definition);
        yield return ("Table header", TableHeader);
        yield return ("Table cell", TableCell);
        yield return ("Table caption", TableCaption);
        yield return ("Footnote", Footnote);
        yield return ("Footer", Footer);
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>A style sheet from its JSON; null when the text is not one. Missing parts take their defaults.</summary>
    public static StyleSheet? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var sheet = JsonSerializer.Deserialize<StyleSheet>(json, Json);
            sheet?.Repair();
            return sheet;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public StyleSheet Clone() => FromJson(ToJson())!;

    /// <summary>Brings a sheet read from a file back into what the app can lay out: six headings, three levels, sane numbers.</summary>
    public void Repair()
    {
        var fresh = new StyleSheet();
        Headings ??= [];
        while (Headings.Count < 6)
        {
            Headings.Add(fresh.Headings[Headings.Count].Clone());
        }

        Bullets ??= [];
        while (Bullets.Count < 3)
        {
            Bullets.Add(fresh.Bullets[Bullets.Count]);
        }

        Numbers ??= [];
        while (Numbers.Count < 3)
        {
            Numbers.Add(fresh.Numbers[Numbers.Count]);
        }

        Paragraph ??= fresh.Paragraph;
        ListItem ??= fresh.ListItem;
        Term ??= fresh.Term;
        Definition ??= fresh.Definition;
        Footer ??= fresh.Footer;
        Footnote ??= fresh.Footnote;
        TableHeader ??= fresh.TableHeader;
        TableCell ??= fresh.TableCell;
        TableCaption ??= fresh.TableCaption;
        TableHeaderBackground = Rgb.TryParse(TableHeaderBackground, out _) ? TableHeaderBackground : fresh.TableHeaderBackground;
        TableCellBackground = Rgb.TryParse(TableCellBackground, out _) ? TableCellBackground : fresh.TableCellBackground;
        if (string.IsNullOrWhiteSpace(Font))
        {
            Font = fresh.Font;
        }

        if (Paper is not ("A4" or "Letter"))
        {
            Paper = "A4";
        }

        foreach (var (_, style) in Entries())
        {
            style.Size = Math.Clamp(double.IsFinite(style.Size) ? style.Size : 11, 6, 72);
            style.LineHeight = Math.Clamp(double.IsFinite(style.LineHeight) ? style.LineHeight : 1.3, 1, 3);
            style.SpaceBefore = Math.Clamp(double.IsFinite(style.SpaceBefore) ? style.SpaceBefore : 0, 0, 72);
            style.SpaceAfter = Math.Clamp(double.IsFinite(style.SpaceAfter) ? style.SpaceAfter : 0, 0, 72);
            if (!Rgb.TryParse(style.Color, out _))
            {
                style.Color = Ink;
            }
        }

        // (A number that is none, from a file edited by hand, would pass through a plain clamp.)
        static double Within(double value, double low, double high, double otherwise) => double.IsFinite(value) ? Math.Clamp(value, low, high) : otherwise;
        MarginTop = Within(MarginTop, 10, 60, fresh.MarginTop);
        MarginBottom = Within(MarginBottom, 10, 60, fresh.MarginBottom);
        MarginLeft = Within(MarginLeft, 10, 60, fresh.MarginLeft);
        MarginRight = Within(MarginRight, 10, 60, fresh.MarginRight);
        ListIndent = Within(ListIndent, 9, 54, fresh.ListIndent);
        DefinitionIndent = Within(DefinitionIndent, 0, 72, fresh.DefinitionIndent);
        HeaderImageHeight = Within(HeaderImageHeight, 5, 30, fresh.HeaderImageHeight);
        if (!Rgb.TryParse(LinkColor, out _))
        {
            LinkColor = fresh.LinkColor;
        }
    }
}

/// <summary>A colour of ink, and how well it reads on white paper.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb White = new(0xFF, 0xFF, 0xFF);

    public static bool TryParse(string? text, out Rgb color)
    {
        color = default;
        if (text is null || text.Length != 7 || text[0] != '#')
        {
            return false;
        }

        if (!int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
        {
            return false;
        }

        color = new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public static Rgb Parse(string? text, Rgb fallback = default) => TryParse(text, out var c) ? c : fallback;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");

    /// <summary>Relative luminance as WCAG 2 defines it.</summary>
    public double Luminance
    {
        get
        {
            static double Channel(byte v)
            {
                double c = v / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(R) + 0.7152 * Channel(G) + 0.0722 * Channel(B);
        }
    }

    /// <summary>The WCAG contrast ratio between two colours, 1 to 21.</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double la = a.Luminance, lb = b.Luminance;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
