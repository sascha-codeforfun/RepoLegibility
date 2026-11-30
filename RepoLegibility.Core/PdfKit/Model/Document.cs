using System.Text;

namespace AccessibleDocWriter.Core.Model;

/// <summary>What a block is. These are all there are: the app has no other kind of content.</summary>
public enum BlockKind
{
    Paragraph,
    Heading,
    BulletItem,
    NumberItem,
    Term,
    Definition,
    Image,

    /// <summary>A simple table: a header row, rows of cells, nothing merged.</summary>
    Table,
}

/// <summary>
/// A stretch of text in one look. Strong and emphasis are meanings, not looks: they are written
/// as bold and italic, and a screen reader may announce them.
/// </summary>
public sealed class Inline
{
    public Inline()
    {
    }

    public Inline(string text)
    {
        Text = text;
    }

    public string Text { get; set; } = string.Empty;

    public bool Strong { get; set; }

    public bool Emphasis { get; set; }

    /// <summary>The language of this stretch when it is not the document's (BCP 47, "en" or "en-GB"); null otherwise.</summary>
    public string? Language { get; set; }

    /// <summary>An absolute address (https:, http:, mailto:) the text leads to; null for plain text.</summary>
    public string? Link { get; set; }

    /// <summary>What the link is, for a reader who hears it out of context; null means the link's own text.</summary>
    public string? LinkDescription { get; set; }

    /// <summary>
    /// A footnote set at this place. Such an inline has no text of its own: it stands where the note's
    /// number goes, and this is the note's text (strong, emphasis, links and language marks; no notes
    /// within notes). Null for ordinary text.
    /// </summary>
    public List<Inline>? Note { get; set; }

    public bool IsNote => Note is not null;

    /// <summary>The note's words, without their looks.</summary>
    public string NoteText => Note is null ? string.Empty : string.Concat(Note.Select(n => n.Text));

    public Inline Clone()
    {
        var copy = (Inline)MemberwiseClone();
        copy.Note = Note?.Select(n => n.Clone()).ToList();
        return copy;
    }

    /// <summary>A footnote with this text.</summary>
    public static Inline Footnote(params Inline[] text) => new() { Note = [.. text] };

    /// <summary>Neighbouring runs of the same look become one, empty runs go; a footnote stays where it is.</summary>
    public static List<Inline> Tidy(IEnumerable<Inline> inlines, bool notes = true)
    {
        var tidy = new List<Inline>();
        foreach (var inline in inlines)
        {
            if (inline.IsNote)
            {
                // A note has no text of its own and holds no notes itself.
                if (notes)
                {
                    tidy.Add(new Inline { Note = Tidy(inline.Note!, notes: false) });
                }

                continue;
            }

            if (inline.Text.Length == 0)
            {
                continue;
            }

            if (tidy.Count > 0 && tidy[^1].SameLookAs(inline))
            {
                tidy[^1].Text += inline.Text;
            }
            else
            {
                tidy.Add(inline.Clone());
            }
        }

        return tidy;
    }

    /// <summary>True when the two could be one run: everything but the text is the same. A footnote is never part of a run.</summary>
    public bool SameLookAs(Inline other) =>
        !IsNote && !other.IsNote && Strong == other.Strong && Emphasis == other.Emphasis && Language == other.Language
        && Link == other.Link && LinkDescription == other.LinkDescription;
}

/// <summary>A picture: a logo, a pictogram, a diagram. It says what it shows, or that it shows nothing.</summary>
public sealed class DocImage
{
    /// <summary>The file's bytes: PNG or JPEG. For an SVG, the PNG drawn from it.</summary>
    public byte[] Data { get; set; } = [];

    /// <summary>
    /// The SVG file, when the picture is one: the PDF draws it as outlines and the .docx stores it,
    /// with <see cref="Data"/> as the copy for programs that cannot show SVG. Null for PNG and JPEG.
    /// </summary>
    public byte[]? Svg { get; set; }

    /// <summary>What the picture shows, for a reader who cannot see it.</summary>
    public string? Alt { get; set; }

    /// <summary>The picture carries no information; a screen reader skips it.</summary>
    public bool Decorative { get; set; }

    /// <summary>Width on the page in millimetres; null means the picture's own size at 96 pixels per inch.</summary>
    public double? WidthMm { get; set; }

    /// <summary>True when the picture is ready for an accessible file: described, or marked decorative.</summary>
    public bool IsDescribed => Decorative || !string.IsNullOrWhiteSpace(Alt);

    public DocImage Clone() => new() { Data = Data, Svg = Svg, Alt = Alt, Decorative = Decorative, WidthMm = WidthMm };
}

/// <summary>One block of the document: a heading, a paragraph, a list item, a term, a definition or a picture.</summary>
public sealed class Block
{
    public Block()
    {
    }

    public Block(BlockKind kind, string text, int level = 1)
    {
        Kind = kind;
        Level = level;
        if (text.Length > 0)
        {
            Inlines.Add(new Inline(text));
        }
    }

    public BlockKind Kind { get; set; }

    /// <summary>Heading level 1 to 6, or list depth 1 to 3. 1 for everything else.</summary>
    public int Level { get; set; } = 1;

    public List<Inline> Inlines { get; set; } = [];

    /// <summary>The picture of an Image block.</summary>
    public DocImage? Image { get; set; }

    /// <summary>The table, for a block of that kind; such a block has no text of its own.</summary>
    public DocTable? Table { get; set; }

    public bool IsListItem => Kind is BlockKind.BulletItem or BlockKind.NumberItem;

    public string PlainText
    {
        get
        {
            var sb = new StringBuilder();
            foreach (var inline in Inlines)
            {
                if (!inline.IsNote)
                {
                    sb.Append(inline.Text);
                }
            }

            return sb.ToString();
        }
    }

    /// <summary>True when there is nothing to show: no picture and only white space.</summary>
    public bool IsEmpty => Kind switch
    {
        BlockKind.Image => Image is null || Image.Data.Length == 0,
        BlockKind.Table => Table is null || Table.Rows.Count == 0 || Table.ColumnCount == 0,
        _ => string.IsNullOrWhiteSpace(PlainText) && !Inlines.Any(i => i.IsNote),
    };

    /// <summary>Neighbouring runs of the same look become one, empty runs go; a table is made regular.</summary>
    public void Tidy()
    {
        Inlines = Inline.Tidy(Inlines);
        Table?.Tidy();
    }

    /// <summary>The block's footnotes, in the order they stand in the text.</summary>
    public IEnumerable<Inline> Notes => Inlines.Where(i => i.IsNote);
}

/// <summary>The page header: up to three pictures, left, centre and right. A logo, a pictogram.</summary>
public sealed class DocHeader
{
    public DocImage? Left { get; set; }

    public DocImage? Center { get; set; }

    public DocImage? Right { get; set; }

    public bool IsEmpty => Left is null && Center is null && Right is null;

    public IEnumerable<(int Slot, DocImage Image)> Slots()
    {
        if (Left is not null)
        {
            yield return (0, Left);
        }

        if (Center is not null)
        {
            yield return (1, Center);
        }

        if (Right is not null)
        {
            yield return (2, Right);
        }
    }

    public void Set(int slot, DocImage? image)
    {
        switch (slot)
        {
            case 0: Left = image; break;
            case 1: Center = image; break;
            default: Right = image; break;
        }
    }
}

/// <summary>The page footer: the document's title on the left, "page 1 of 3" on the right, each on or off.</summary>
public sealed class DocFooter
{
    public bool ShowTitle { get; set; } = true;

    public bool ShowPageNumbers { get; set; } = true;

    public bool IsEmpty => !ShowTitle && !ShowPageNumbers;
}

/// <summary>
/// A short document: its properties, its blocks in reading order, the pictures of its header, what
/// its footer shows, and the style sheet that says how each kind of block looks.
/// </summary>
public sealed class Document
{
    /// <summary>The title a reader hears first and the PDF's window shows. Required for an accessible file.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The language the document is written in (BCP 47, "de-DE"). Required for an accessible file.</summary>
    public string Language { get; set; } = "de-DE";

    public string Description { get; set; } = string.Empty;

    public string Author { get; set; } = string.Empty;

    public string Keywords { get; set; } = string.Empty;

    public DocHeader Header { get; set; } = new();

    public DocFooter Footer { get; set; } = new();

    public StyleSheet Styles { get; set; } = new();

    public List<Block> Blocks { get; set; } = [];
}

/// <summary>Language tags as the app accepts them: a language, optionally a script and a region.</summary>
public static class LanguageTag
{
    /// <summary>The languages offered first; any other valid tag can be typed.</summary>
    public static readonly IReadOnlyList<(string Tag, string Name)> Common =
    [
        ("de-DE", "German (Germany)"), ("de-AT", "German (Austria)"), ("de-CH", "German (Switzerland)"),
        ("en-GB", "English (United Kingdom)"), ("en-US", "English (United States)"),
        ("fr-FR", "French"), ("it-IT", "Italian"), ("es-ES", "Spanish"), ("nl-NL", "Dutch"),
        ("pl-PL", "Polish"), ("tr-TR", "Turkish"), ("la", "Latin"),
    ];

    /// <summary>True for "de", "de-DE", "sr-Latn-RS": two or three letters, then optional script and region.</summary>
    public static bool IsValid(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return false;
        }

        var parts = tag.Split('-');
        if (parts.Length > 3 || parts[0].Length is < 2 or > 3 || !parts[0].All(char.IsAsciiLetter))
        {
            return false;
        }

        for (int i = 1; i < parts.Length; i++)
        {
            bool script = parts[i].Length == 4 && parts[i].All(char.IsAsciiLetter);
            bool region = (parts[i].Length == 2 && parts[i].All(char.IsAsciiLetter)) || (parts[i].Length == 3 && parts[i].All(char.IsAsciiDigit));
            if (!script && !region)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The language part alone: "de" of "de-DE".</summary>
    public static string Primary(string tag)
    {
        int dash = tag.IndexOf('-');
        return (dash < 0 ? tag : tag[..dash]).ToLowerInvariant();
    }
}
