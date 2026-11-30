using AccessibleDocWriter.Core.Fonts;
using AccessibleDocWriter.Core.Images;
using AccessibleDocWriter.Core.Model;

namespace AccessibleDocWriter.Core.Layout;

/// <summary>
/// One element of the document's logical structure, as a tagged PDF records it: a heading, a
/// paragraph, a list, a figure. The layout says which element each piece of the page belongs to;
/// the PDF writer hangs an element into the tree the moment its first content is drawn, so the
/// tree's order is the reading order and an element with no content never appears.
/// </summary>
public sealed class StructNode
{
    public StructNode(string type, StructNode? parent)
    {
        Type = type;
        Parent = parent;
    }

    /// <summary>The standard structure type: Document, H1…H6, P, L, LI, Lbl, LBody, Figure, Link, Span.</summary>
    public string Type { get; }

    public StructNode? Parent { get; }

    /// <summary>The element's language when it differs from the document's.</summary>
    public string? Language { get; init; }

    /// <summary>A figure's alternative text.</summary>
    public string? Alt { get; init; }

    /// <summary>A list's kind of label: Disc, Circle, Square, Decimal, LowerAlpha, UpperAlpha, LowerRoman, UpperRoman, None.</summary>
    public string? ListNumbering { get; init; }

    /// <summary>A figure's place on its page in PDF coordinates (left, bottom, right, top), set when it is placed.</summary>
    public double[]? BBox { get; set; }

    /// <summary>The element's identifier, unique in the document; a footnote must have one (PDF/UA-1, 7.9).</summary>
    public string? Id { get; init; }

    /// <summary>On a footnote's reference in the text: the note it refers to, which follows the reference's block in the structure.</summary>
    public StructNode? Target { get; init; }

    /// <summary>On a table's header cell: what it names, "Column", "Row" or "Both".</summary>
    public string? Scope { get; init; }

    /// <summary>On a footnote: where it stands (page, and its upper left corner from the page's top left), once the pages are made.</summary>
    public (int Page, double X, double Top)? Place { get; set; }
}

/// <summary>Something drawn on a page. With no <see cref="Node"/> it is an artifact: drawn, but not part of what is read.</summary>
public abstract class PageItem
{
    public StructNode? Node { get; init; }

    /// <summary>For an artifact: "Header", "Footer", or null for plain decoration.</summary>
    public string? Artifact { get; init; }
}

/// <summary>Glyphs of one font in one look on one line. <see cref="Texts"/> gives each glyph's characters.</summary>
public sealed class TextItem : PageItem
{
    public required FontFace Face { get; init; }

    public bool FakeBold { get; init; }

    public bool FakeItalic { get; init; }

    public required double Size { get; init; }

    public required Rgb Color { get; init; }

    public List<ushort> Glyphs { get; } = [];

    public List<string> Texts { get; } = [];

    /// <summary>Positions in points from the page's top left corner.</summary>
    public double X { get; set; }

    public double Width { get; set; }

    public double Baseline { get; set; }

    public double Top { get; set; }

    public double Bottom { get; set; }

    /// <summary>The address this text leads to (already normalised), with what the link is called.</summary>
    public string? LinkUri { get; init; }

    public string? LinkDescription { get; init; }

    /// <summary>On a footnote's number in the text: the note a click on it leads to. Null for other text.</summary>
    public StructNode? Jump { get; init; }

    /// <summary>How far the text is raised above the line's baseline: a footnote's number.</summary>
    public double Rise { get; init; }

    /// <summary>True for the text of a footnote at the bottom of the page, which is no part of the column above it.</summary>
    public bool InNote { get; init; }
}

/// <summary>A thin line across part of the page: the one above the footnotes. Drawn, not read.</summary>
public sealed class RuleItem : PageItem
{
    public double X { get; init; }

    /// <summary>The line's upper edge, from the top of the page.</summary>
    public double Y { get; init; }

    public double Width { get; init; }

    public double Thickness { get; init; }

    public Rgb Color { get; init; }
}

/// <summary>A picture on a page, in points from the page's top left corner.</summary>
/// <summary>A filled box behind the text: the colour behind a table's cell, or a line between its rows. Never read.</summary>
public sealed class BoxItem : PageItem
{
    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }

    public Rgb Color { get; init; }
}

/// <summary>Nothing to draw: an element that is there without content, such as a table's empty cell.</summary>
public sealed class MarkItem : PageItem
{
}

public sealed class ImageItem : PageItem
{
    public required PixelImage Pixels { get; init; }

    /// <summary>The same object for every use of one picture, so it is stored once in the file.</summary>
    public required DocImage Source { get; init; }

    public double X { get; set; }

    public double Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }
}

public sealed class PageLayout
{
    /// <summary>In reading order: the header's pictures, the text, the footer.</summary>
    public List<PageItem> Items { get; } = [];
}

/// <summary>
/// Where a page begins in the document: the block (its index among the document's blocks) and the
/// character of that block's text the page's first line starts with (0 at a block's start).
/// </summary>
public sealed record PageStart(int Page, int Block, int Offset);

/// <summary>A bookmark: a heading, where it is.</summary>
public sealed record OutlineEntry(string Title, int Level, int Page, double Top);

public sealed class LayoutResult
{
    public required double PageWidth { get; init; }

    public required double PageHeight { get; init; }

    public List<PageLayout> Pages { get; } = [];

    public required StructNode Root { get; init; }

    public List<OutlineEntry> Outline { get; } = [];

    /// <summary>Where every page after the first begins, so an editor can show the breaks before anything is exported.</summary>
    public List<PageStart> PageStarts { get; } = [];

    /// <summary>The widths of each table's columns, in points, by the table's block.</summary>
    public Dictionary<int, double[]> TableColumns { get; } = [];

    /// <summary>Characters no installed font can draw, as "U+2603 (☃)". Any entry stops the export.</summary>
    public SortedSet<string> Missing { get; } = new(StringComparer.Ordinal);

    /// <summary>What is not exactly as the style sheet asks: an imitated bold, a character taken from another font.</summary>
    public SortedSet<string> Notes { get; } = new(StringComparer.Ordinal);
}

/// <summary>The document cannot be laid out; the message says why, in plain words.</summary>
public sealed class LayoutException : Exception
{
    public LayoutException()
    {
    }

    public LayoutException(string message)
        : base(message)
    {
    }

    public LayoutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
