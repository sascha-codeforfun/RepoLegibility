using System.Globalization;
using System.Text;
using AccessibleDocWriter.Core.Fonts;
using AccessibleDocWriter.Core.Layout;
using AccessibleDocWriter.Core.Model;

namespace RepoLegibility.Core.Report;

// The report's own layout. It turns the parts of a report (paragraphs, headings, boxes, tables, lists,
// code) into pages of placed text, boxes and lines, each tied to its place in the document's structure,
// for the tagged PDF writer in PdfKit. The writer and the fonts are AccessibleDocWriter's, copied
// unchanged; this file is what RepoLegibility adds, because a report has parts a letter doesn't.

/// <summary>A stretch of text in one look.</summary>
internal sealed record Run(string Text)
{
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public bool Mono { get; init; }
    public Rgb? Color { get; init; }
    public double? Size { get; init; }

    /// <summary>A coloured field behind the text: a tag such as "Opaque". The word says it; the colour only repeats it.</summary>
    public Rgb? Back { get; init; }

    /// <summary>The place in this file the text leads to, by its name; null for plain text.</summary>
    public string? Jump { get; init; }

    /// <summary>What the link is, for someone who hears it without its surroundings: "Finding #14, C-6c5a32".</summary>
    public string? JumpWords { get; init; }
}

internal abstract class Part
{
    /// <summary>Space above, left out at the top of a page.</summary>
    public double Before { get; init; }
    public double After { get; init; }
}

/// <summary>A paragraph or a heading. A line break in a run's text starts a new line.</summary>
internal sealed class Para : Part
{
    public Para(params Run[] runs) => Runs = [.. runs];

    public List<Run> Runs { get; }

    /// <summary>The structure type: P, or H1 to H6.</summary>
    public string Tag { get; init; } = "P";
    public double Size { get; init; } = 10;
    public Rgb Color { get; init; } = Paper.Ink;
    public bool Bold { get; init; }
    public double LineHeight { get; init; } = 1.32;
    public bool KeepWithNext { get; init; }
    public bool BreakBefore { get; init; }

    /// <summary>The name links jump to this paragraph by.</summary>
    public string? Anchor { get; init; }

    /// <summary>A bookmark: its title, and its level in the bookmarks (1 a section, 2 below it).</summary>
    public (string Title, int Level)? Outline { get; init; }
}

/// <summary>Parts held together by a background, a stripe on the left, or just an indent.</summary>
internal sealed class Box : Part
{
    public List<Part> Parts { get; } = [];
    public Rgb? Back { get; init; }
    public Rgb? Stripe { get; init; }
    public double Pad { get; init; } = 8;

    /// <summary>The room its first lines need on a page, so a heading isn't left alone at a page's end.</summary>
    public double KeepStart { get; init; } = 48;
}

/// <summary>A table: rows of cells. Its header row is repeated at the top of every further page.</summary>
internal sealed class Grid : Part
{
    /// <summary>Each column's width in points; 0 shares what is left equally.</summary>
    public required double[] Columns { get; init; }
    public List<Para[]> Rows { get; } = [];

    /// <summary>The first row names the columns.</summary>
    public bool HeaderRow { get; init; }

    /// <summary>The first cell of each row names the row.</summary>
    public bool LabelColumn { get; init; }

    /// <summary>A line under every row.</summary>
    public bool Rules { get; init; }

    /// <summary>The names links jump to its rows by, row for row; null for a row without one.</summary>
    public List<string?> Anchors { get; } = [];
}

/// <summary>A list with bullets.</summary>
internal sealed class Bullets : Part
{
    public List<Para> Items { get; } = [];
}

/// <summary>Lines of source code, numbered, one of them marked.</summary>
internal sealed class CodeBlock : Part
{
    public List<(string Number, List<Run> Runs, bool Focus)> Lines { get; } = [];
}

/// <summary>A line to write on: a label, then a rule.</summary>
internal sealed class WriteLine : Part
{
    public required string Label { get; init; }
    public double Width { get; init; } = 220;
}

/// <summary>What the layout made, and what it could not draw as written.</summary>
internal sealed record FlowResult(LayoutResult Layout, int Replaced);

/// <summary>Lays the parts of a report out on A4 pages.</summary>
internal sealed class Flow
{
    public const double PageWidth = 595.276, PageHeight = 841.89;
    private const double MarginLeft = 51, MarginRight = 51, MarginTop = 51, MarginBottom = 64;
    private const double FooterTop = PageHeight - 40;

    private static readonly string[] BodyFamilies = ["Segoe UI", "Arial", "DejaVu Sans", "Liberation Sans", "Noto Sans"];
    private static readonly string[] MonoFamilies = ["Consolas", "Cascadia Mono", "DejaVu Sans Mono", "Liberation Mono", "Courier New"];

    private readonly FontLibrary fonts;
    private readonly string body, mono;
    private readonly LayoutResult result;
    private readonly Dictionary<(string, bool, bool), IReadOnlyList<FaceChoice>> chains = [];
    private readonly Dictionary<string, StructNode> anchors = new(StringComparer.Ordinal);
    private readonly HashSet<string> known = new(StringComparer.Ordinal);
    private readonly List<Frame> frames = [];
    private readonly CancellationToken cancel;
    private PageLayout page;
    private double y;
    private int replaced;

    /// <summary>A box that is open: where it began on the current page, and where its background goes in the page's items.</summary>
    private sealed class Frame
    {
        public required Box Box { get; init; }
        public required double X { get; init; }
        public required double Width { get; init; }
        public double Top { get; set; }
        public int Index { get; set; }
    }

    private sealed class Look
    {
        public required string Family { get; init; }
        public bool Bold { get; init; }
        public bool Italic { get; init; }
        public required double Size { get; init; }
        public required Rgb Color { get; init; }
        public StructNode? Node { get; init; }
        public string? Artifact { get; init; }
        public StructNode? Jump { get; init; }
        public string? JumpWords { get; init; }
        public Rgb? Back { get; init; }
    }

    /// <summary>One character as it will be drawn.</summary>
    private sealed class Cluster
    {
        public required string Text { get; init; }
        public required FaceChoice Choice { get; init; }
        public required ushort Glyph { get; init; }
        public required double Advance { get; init; }
        public required Look Look { get; init; }
        public bool IsSpace { get; init; }
        public bool BreakAfter { get; set; }

        /// <summary>A line end written in the text: the line stops here whatever its width.</summary>
        public bool HardBreak { get; init; }
    }

    private sealed class Line
    {
        public List<TextItem> Pieces { get; } = [];
        public List<(double X, double Width, Rgb Color)> Fields { get; } = [];
        public List<(double X, double Width, double Size, Rgb Color)> Underlines { get; } = [];
        public double Height { get; set; }
        public double Ascent { get; set; }

        /// <summary>How far in the line starts: a line of code that runs on stands under its code, not under its number.</summary>
        public double Indent { get; set; }
    }

    private Flow(FontLibrary fonts, CancellationToken cancel)
    {
        this.fonts = fonts;
        this.cancel = cancel;
        body = BodyFamilies.FirstOrDefault(fonts.Has) ?? BodyFamilies[0];
        mono = MonoFamilies.FirstOrDefault(fonts.Has) ?? body;
        result = new LayoutResult { PageWidth = PageWidth, PageHeight = PageHeight, Root = new StructNode("Document", null) };
        page = new PageLayout();
        result.Pages.Add(page);
        y = MarginTop;
    }

    /// <param name="footer">The line at the foot of every page, before "page n of m".</param>
    /// <param name="progress">Parts laid out so far, and how many there are.</param>
    /// <param name="of">The word between the page's number and the count: " of ", or " von " in a German report.</param>
    public static FlowResult Lay(IReadOnlyList<Part> parts, string footer, FontLibrary fonts, Action<int, int>? progress, CancellationToken cancel, string of = " of ")
    {
        var flow = new Flow(fonts, cancel);
        if (fonts.Chain(flow.body, false, false).Count == 0)
            throw new ReportException("No font on this computer can be embedded in a PDF, so the report can't be written.");
        foreach (var part in parts) flow.Collect(part);
        for (int i = 0; i < parts.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            flow.Place(parts[i], MarginLeft, PageWidth - MarginLeft - MarginRight, flow.result.Root);
            progress?.Invoke(i + 1, parts.Count);
        }
        flow.Footers(footer, of);
        return new FlowResult(flow.result, flow.replaced);
    }

    /// <summary>The names that will be places, so a link to a name nothing carries stays plain text.</summary>
    private void Collect(Part part)
    {
        switch (part)
        {
            case Para { Anchor: { } a }: known.Add(a); break;
            case Box box: foreach (var p in box.Parts) Collect(p); break;
            case Grid grid: foreach (var a in grid.Anchors) if (a is not null) known.Add(a); break;
        }
    }

    private StructNode Anchor(string name)
    {
        if (!anchors.TryGetValue(name, out var node)) anchors[name] = node = new StructNode("Span", null);
        return node;
    }

    private double Bottom => PageHeight - MarginBottom;
    private bool AtTop => Math.Abs(y - MarginTop) < 0.01;

    // ---- pages and boxes -------------------------------------------------------------------------

    private void NewPage()
    {
        // A box that runs on keeps its background to the foot of this page and takes it up again on the next.
        for (int i = frames.Count - 1; i >= 0; i--) Paint(frames[i], y);
        page = new PageLayout();
        result.Pages.Add(page);
        y = MarginTop;
        foreach (var frame in frames)
        {
            frame.Top = y;
            frame.Index = 0;
        }
    }

    /// <summary>The background and stripe of a box from where it began on this page down to <paramref name="bottom"/>.</summary>
    private void Paint(Frame frame, double bottom)
    {
        if (bottom - frame.Top < 0.5) return;
        int at = Math.Min(frame.Index, page.Items.Count);
        if (frame.Box.Stripe is { } stripe)
            page.Items.Insert(at, new BoxItem { X = frame.X, Y = frame.Top, Width = 3, Height = bottom - frame.Top, Color = stripe });
        if (frame.Box.Back is { } back)
            page.Items.Insert(at, new BoxItem { X = frame.X, Y = frame.Top, Width = frame.Width, Height = bottom - frame.Top, Color = back });
    }

    private void Space(double amount)
    {
        if (!AtTop) y = Math.Min(Bottom, y + amount);
    }

    // ---- parts -----------------------------------------------------------------------------------

    private void Place(Part part, double x, double width, StructNode parent)
    {
        switch (part)
        {
            case Para para:
                if (para.BreakBefore && !AtTop) NewPage();
                Space(para.Before);
                PlacePara(para, x, width, parent);
                y += para.After;
                break;
            case Box box:
                Space(box.Before);
                PlaceBox(box, x, width, parent);
                y += box.After;
                break;
            case Grid grid:
                Space(grid.Before);
                PlaceGrid(grid, x, width, parent);
                y += grid.After;
                break;
            case Bullets list:
                Space(list.Before);
                PlaceBullets(list, x, width, parent);
                y += list.After;
                break;
            case CodeBlock code:
                Space(code.Before);
                PlaceCode(code, x, width, parent);
                y += code.After;
                break;
            case WriteLine line:
                Space(line.Before);
                PlaceWriteLine(line, x, width, parent);
                y += line.After;
                break;
        }
    }

    private void PlacePara(Para para, double x, double width, StructNode parent)
    {
        var node = new StructNode(para.Tag, parent);
        var lines = Lines(Shape(para, node), width, para.LineHeight);
        if (lines.Count == 0) return;
        double height = lines.Sum(l => l.Height);
        // A heading goes with what it heads: with too little room under it, it starts the next page.
        if (!AtTop && (para.KeepWithNext ? y + height + 40 > Bottom : y + lines[0].Height > Bottom)) NewPage();

        for (int i = 0; i < lines.Count; i++)
        {
            if (y + lines[i].Height > Bottom + 0.01 && !AtTop) NewPage();
            if (i == 0)
            {
                if (para.Anchor is { } anchor) Anchor(anchor).Place = (result.Pages.Count - 1, x, y);
                if (para.Outline is { } outline) result.Outline.Add(new OutlineEntry(outline.Title, outline.Level, result.Pages.Count - 1, y));
            }
            Put(lines[i], x);
        }
    }

    private void PlaceBox(Box box, double x, double width, StructNode parent)
    {
        if (!AtTop && y + box.KeepStart > Bottom) NewPage();
        var frame = new Frame { Box = box, X = x, Width = width, Top = y, Index = page.Items.Count };
        frames.Add(frame);
        y += box.Pad;
        double left = x + box.Pad + (box.Stripe is null ? 0 : 3), inner = width - 2 * box.Pad - (box.Stripe is null ? 0 : 3);
        foreach (var part in box.Parts) Place(part, left, inner, parent);
        y += box.Pad;
        frames.Remove(frame);
        Paint(frame, y);
    }

    private void PlaceBullets(Bullets list, double x, double width, StructNode parent)
    {
        const double indent = 13;
        var listNode = new StructNode("L", parent) { ListNumbering = "Disc" };
        foreach (var item in list.Items)
        {
            var itemNode = new StructNode("LI", listNode);
            var label = new StructNode("Lbl", itemNode);
            var bodyNode = new StructNode("LBody", itemNode);
            var lines = Lines(Shape(item, bodyNode), width - indent, item.LineHeight);
            if (lines.Count == 0) continue;
            var mark = Lines(Shape(new Para(new Run("•")) { Size = item.Size, Color = item.Color }, label), indent, item.LineHeight)[0];
            for (int i = 0; i < lines.Count; i++)
            {
                if (y + lines[i].Height > Bottom + 0.01 && !AtTop) NewPage();
                if (i == 0)
                {
                    // The bullet first: it is read before its item.
                    double top = y;
                    Put(mark, x + 2);
                    y = top;
                }
                Put(lines[i], x + indent);
            }
            y += item.After;
        }
    }

    private void PlaceCode(CodeBlock code, double x, double width, StructNode parent)
    {
        const double pad = 6, size = 8;
        var box = new Box { Back = Paper.CodeBack, Pad = pad, KeepStart = 30 };
        if (!AtTop && y + box.KeepStart > Bottom) NewPage();
        var frame = new Frame { Box = box, X = x, Width = width, Top = y, Index = page.Items.Count };
        frames.Add(frame);
        y += pad;
        foreach (var (number, runs, focus) in code.Lines)
        {
            var para = new Para([new Run(number + "  ") { Color = Paper.Muted, Mono = true }, .. runs.Select(r => r with { Mono = true })]) { Size = size, LineHeight = 1.3 };
            var clusters = Shape(para, new StructNode("P", parent), keepSpaces: true);
            // The number and the code's own indentation stay on the first line; what runs on stands under the code.
            int lead = Math.Min(clusters.Count, number.Length + 2);
            int first = lead;
            while (first < clusters.Count && clusters[first].IsSpace) first++;
            for (int i = 0; i < first && i < clusters.Count; i++) clusters[i].BreakAfter = false;
            var lines = Lines(clusters, width - 2 * pad, para.LineHeight, clusters.Take(lead).Sum(c => c.Advance));
            foreach (var line in lines)
            {
                if (y + line.Height > Bottom - pad + 0.01 && !AtTop) { y += pad; NewPage(); y += pad; }
                // The finding's own line, marked; its number says which it is as well.
                if (focus) page.Items.Add(new BoxItem { X = x + 1, Y = y, Width = width - 2, Height = line.Height, Color = Paper.FocusBack });
                Put(line, x + pad);
            }
        }
        y += pad;
        frames.Remove(frame);
        Paint(frame, y);
    }

    private void PlaceWriteLine(WriteLine line, double x, double width, StructNode parent)
    {
        var lines = Lines(Shape(new Para(new Run(line.Label)), new StructNode("P", parent)), width, 1.3);
        if (lines.Count == 0) return;
        if (y + lines[0].Height + 4 > Bottom && !AtTop) NewPage();
        double labelWidth = lines[0].Pieces.Sum(p => p.Width);
        double baseline = y + lines[0].Ascent;
        Put(lines[0], x);
        // The line to write on is drawn, not typed as underscores: nothing for a screen reader to spell out.
        page.Items.Add(new RuleItem { X = x + labelWidth + 8, Y = baseline + 2, Width = Math.Min(line.Width, width - labelWidth - 8), Thickness = 0.6, Color = Paper.Muted, Artifact = "Layout" });
    }

    // ---- tables ----------------------------------------------------------------------------------

    private void PlaceGrid(Grid grid, double x, double width, StructNode parent)
    {
        const double padX = 5, padY = 3;
        if (grid.Rows.Count == 0) return;
        int columns = grid.Columns.Length;
        double fixedWidth = grid.Columns.Sum();
        int shared = grid.Columns.Count(c => c <= 0);
        var widths = grid.Columns.Select(c => c > 0 ? c : Math.Max(40, (width - fixedWidth) / Math.Max(1, shared))).ToArray();
        var lefts = new double[columns];
        for (int c = 1; c < columns; c++) lefts[c] = lefts[c - 1] + widths[c - 1];

        var table = new StructNode("Table", parent);

        List<Line>[] Cells(Para[] row, StructNode?[] nodes) =>
            Enumerable.Range(0, columns).Select(c => c < row.Length
                ? Lines(Shape(row[c], nodes[c]), widths[c] - 2 * padX, row[c].LineHeight)
                : new List<Line>()).ToArray();

        void Header()
        {
            // The header row again on a further page is for the eye only: drawn, and not read twice.
            var cells = Cells(grid.Rows[0], new StructNode?[columns]);
            double height = cells.Max(l => l.Sum(ln => ln.Height)) + 2 * padY;
            Band(cells, height, header: true);
        }

        void Band(List<Line>[] cells, double height, bool header)
        {
            double top = y;
            if (header) page.Items.Add(new BoxItem { X = x, Y = top, Width = widths.Sum(), Height = height, Color = Paper.HeadBack });
            for (int c = 0; c < columns; c++)
            {
                y = top + padY;
                foreach (var line in cells[c]) Put(line, x + lefts[c] + padX);
            }
            y = top + height;
            if (grid.Rules || header)
                page.Items.Add(new RuleItem { X = x, Y = y - 0.5, Width = widths.Sum(), Thickness = header ? 0.8 : 0.5, Color = header ? Paper.Muted : Paper.Rule, Artifact = "Layout" });
        }

        for (int r = 0; r < grid.Rows.Count; r++)
        {
            cancel.ThrowIfCancellationRequested();
            bool header = grid.HeaderRow && r == 0;
            var rowNode = new StructNode("TR", table);
            var nodes = new StructNode?[columns];
            for (int c = 0; c < columns; c++)
                nodes[c] = header ? new StructNode("TH", rowNode) { Scope = "Column" }
                    : grid.LabelColumn && c == 0 ? new StructNode("TH", rowNode) { Scope = "Row" }
                    : new StructNode("TD", rowNode);
            var cells = Cells(grid.Rows[r], nodes);
            double height = cells.Max(l => l.Sum(ln => ln.Height)) + 2 * padY;
            double room = Bottom - MarginTop;

            if (y + height > Bottom + 0.01 && !AtTop)
            {
                NewPage();
                if (grid.HeaderRow && r > 0) Header();
            }
            if (r < grid.Anchors.Count && grid.Anchors[r] is { } anchor) Anchor(anchor).Place = (result.Pages.Count - 1, x, y);
            // An empty cell still takes its place in the row.
            for (int c = 0; c < columns; c++)
                if (cells[c].Count == 0) page.Items.Add(new MarkItem { Node = nodes[c] });

            if (height <= room - (grid.HeaderRow ? 30 : 0) || cells.All(l => l.Count <= 1))
            {
                Band(cells, height, header);
                continue;
            }

            // A row taller than a page: its cells run on, page after page.
            var at = new int[columns];
            while (Enumerable.Range(0, columns).Any(c => at[c] < cells[c].Count))
            {
                double space = Bottom - y - 2 * padY;
                var part = new List<Line>[columns];
                double tallest = 0;
                for (int c = 0; c < columns; c++)
                {
                    part[c] = [];
                    double used = 0;
                    while (at[c] < cells[c].Count && (used + cells[c][at[c]].Height <= space || (part[c].Count == 0 && AtTop)))
                    {
                        used += cells[c][at[c]].Height;
                        part[c].Add(cells[c][at[c]++]);
                    }
                    tallest = Math.Max(tallest, used);
                }
                if (tallest > 0) Band(part, tallest + 2 * padY, header: false);
                if (Enumerable.Range(0, columns).Any(c => at[c] < cells[c].Count))
                {
                    NewPage();
                    if (grid.HeaderRow) Header();
                }
            }
        }
    }

    // ---- text ------------------------------------------------------------------------------------

    private IReadOnlyList<FaceChoice> Chain(string family, bool bold, bool italic)
    {
        if (!chains.TryGetValue((family, bold, italic), out var chain))
            chains[(family, bold, italic)] = chain = fonts.Chain(family, bold, italic);
        return chain;
    }

    /// <param name="node">The structure element the text belongs to; null for text that is only drawn.</param>
    /// <param name="keepSpaces">Code: the spaces at a line's start are its indentation and stay.</param>
    private List<Cluster> Shape(Para para, StructNode? node, bool keepSpaces = false, string? artifact = null)
    {
        var clusters = new List<Cluster>();
        foreach (var run in para.Runs)
        {
            // A link is an element of its own inside its paragraph; a link to a place nothing carries stays plain text.
            StructNode? jump = run.Jump is { } name && known.Contains(name) && node is not null ? Anchor(name) : null;
            var look = new Look
            {
                Family = run.Mono ? mono : body,
                Bold = run.Bold || para.Bold,
                Italic = run.Italic,
                Size = run.Size ?? para.Size,
                Color = run.Color ?? (jump is not null ? Paper.Link : para.Color),
                Node = jump is not null ? new StructNode("Link", node) : node,
                Artifact = node is null ? artifact : null,
                Jump = jump,
                JumpWords = jump is null ? null : run.JumpWords ?? run.Text,
                Back = run.Back,
            };
            // A tag's field reaches a little past its word on both sides.
            string text = run.Back is null ? run.Text : " " + run.Text + " ";
            ShapeText(text.Replace("\t", "    "), look, clusters);
        }

        if (!keepSpaces)
        {
            int start = 0;
            while (start < clusters.Count && clusters[start].IsSpace) start++;
            clusters.RemoveRange(0, start);
        }
        while (clusters.Count > 0 && (clusters[^1].IsSpace || clusters[^1].HardBreak)) clusters.RemoveAt(clusters.Count - 1);

        // Where a line may end: after spaces, and after the marks long paths, addresses and names are made of.
        for (int i = 0; i < clusters.Count - 1; i++)
        {
            var here = clusters[i];
            var next = clusters[i + 1];
            if (here.IsSpace) here.BreakAfter = !next.IsSpace;
            else if (here.Text is "-" or "‐" or "–" or "/" or "\\" or "," or ";" or "›")
                here.BreakAfter = !next.IsSpace && next.Text != here.Text && i > 0 && !clusters[i - 1].IsSpace && ReferenceEquals(here.Look, next.Look);
        }
        return clusters;
    }

    private void ShapeText(string text, Look look, List<Cluster> clusters)
    {
        var chain = Chain(look.Family, look.Bold, look.Italic);
        int next = 0;
        while (next < text.Length)
        {
            int at = next;
            if (!Rune.TryGetRuneAt(text, at, out var rune))
            {
                next++; // half of a surrogate pair: nothing to draw
                continue;
            }
            next += rune.Utf16SequenceLength;
            int value = rune.Value;
            if (value == '\r') continue;
            if (value == '\n')
            {
                if (clusters.Count > 0 && chain.Count > 0)
                    clusters.Add(new Cluster { Text = " ", Choice = chain[0], Glyph = chain[0].Face.GlyphOf(' '), Advance = 0, Look = look, IsSpace = true, HardBreak = true });
                continue;
            }
            if (value is 0x0B or 0x0C or 0x85 or 0x2028 or 0x2029) value = ' ';
            else if (value < 0x20 || (value >= 0x7F && value <= 0x9F) || value is 0xAD or (>= 0x200B and <= 0x200F) or 0x2060 or 0xFEFF) continue;

            FaceChoice? found = null;
            ushort glyph = 0;
            foreach (var choice in chain)
            {
                glyph = choice.Face.GlyphOf(value);
                if (glyph != 0) { found = choice; break; }
            }
            if (found is not { } face)
            {
                // No font here draws this character. A report has to come out whatever the source holds: the
                // text keeps the character, the page shows a question mark in its place, and the report says so.
                foreach (var choice in chain)
                {
                    glyph = choice.Face.GlyphOf(0xFFFD);
                    if (glyph == 0) glyph = choice.Face.GlyphOf('?');
                    if (glyph != 0) { found = choice; break; }
                }
                if (found is not { } stand) continue;
                face = stand;
                replaced++;
            }

            bool space = value is ' ' or 0x1680 or (>= 0x2000 and <= 0x2006) or 0x2008 or 0x2009 or 0x200A or 0x205F or 0x3000;
            clusters.Add(new Cluster
            {
                Text = char.ConvertFromUtf32(value),
                Choice = face,
                Glyph = glyph,
                Advance = face.Face.AdvanceOf(glyph) / 1000.0 * look.Size,
                Look = look,
                IsSpace = space,
            });
        }
    }

    /// <param name="hang">How far in every line after the first starts.</param>
    private static List<Line> Lines(List<Cluster> clusters, double width, double lineHeight, double hang = 0)
    {
        var lines = new List<Line>();
        int start = 0;
        double full = width;
        while (start < clusters.Count)
        {
            width = lines.Count == 0 ? full : Math.Max(40, full - hang);
            double used = 0;
            int lastBreak = -1, end = clusters.Count;
            for (int i = start; i < clusters.Count; i++)
            {
                var c = clusters[i];
                if (c.HardBreak) { end = i + 1; break; }
                // Spaces at a line's end hang over the edge; anything else that doesn't fit ends the line.
                if (!c.IsSpace && used + c.Advance > width + 0.01 && i > start)
                {
                    end = lastBreak > start ? lastBreak : i; // at the last opportunity, else right here (a long name)
                    break;
                }
                used += c.Advance;
                if (c.BreakAfter) lastBreak = i + 1;
            }
            var line = LineOf(clusters, start, end, lineHeight);
            line.Indent = lines.Count == 0 ? 0 : hang;
            lines.Add(line);
            start = end;
        }
        return lines;
    }

    private static Line LineOf(List<Cluster> clusters, int start, int end, double lineHeight)
    {
        // Spaces that hang over the line's end take no room; the first of them is written all the same,
        // without width, so a reader's software gets "word word" across the line end and not "wordword".
        int hanging = end;
        while (end > start && clusters[end - 1].IsSpace) end--;

        var line = new Line();
        double at = 0;
        TextItem? piece = null;
        Look? pieceLook = null;
        TextItem Open(Cluster c)
        {
            var item = new TextItem
            {
                Face = c.Choice.Face,
                FakeBold = c.Choice.FakeBold,
                FakeItalic = c.Choice.FakeItalic,
                Size = c.Look.Size,
                Color = c.Look.Color,
                Node = c.Look.Node,
                Artifact = c.Look.Artifact,
                LinkDescription = c.Look.JumpWords,
                Jump = c.Look.Jump,
                X = at,
            };
            line.Pieces.Add(item);
            return item;
        }

        for (int i = start; i < end; i++)
        {
            var c = clusters[i];
            if (piece is null || !ReferenceEquals(piece.Face, c.Choice.Face) || !ReferenceEquals(pieceLook, c.Look))
            {
                piece = Open(c);
                pieceLook = c.Look;
            }
            piece.Glyphs.Add(c.Glyph);
            piece.Texts.Add(c.Text);
            piece.Width += c.Advance;
            at += c.Advance;
        }
        if (hanging > end && end > start)
        {
            var space = clusters[end];
            if (piece is null || !ReferenceEquals(piece.Face, space.Choice.Face) || !ReferenceEquals(pieceLook, space.Look))
            {
                piece = Open(space);
                pieceLook = space.Look;
            }
            piece.Glyphs.Add(space.Glyph);
            piece.Texts.Add(space.Text);
        }

        double ascent = 0, descent = 0, height = 0;
        foreach (var p in line.Pieces)
        {
            double unit = p.Size / p.Face.UnitsPerEm;
            ascent = Math.Max(ascent, p.Face.Ascent * unit);
            descent = Math.Max(descent, p.Face.Descent * unit);
            height = Math.Max(height, Math.Max((p.Face.Ascent + p.Face.Descent + p.Face.LineGap) * unit, p.Size * lineHeight));
        }
        line.Height = height;
        line.Ascent = (height - ascent - descent) / 2 + ascent;

        // Fields behind tags and lines under links, from the pieces as they stand on the line.
        for (int i = start; i < end; i++)
        {
            if (i > start && ReferenceEquals(clusters[i].Look, clusters[i - 1].Look)) continue;
            var look = clusters[i].Look;
            if (look.Back is null && look.Jump is null) continue;
            double x = 0, w = 0;
            for (int k = start; k < end; k++)
            {
                if (k < i) x += clusters[k].Advance;
                else if (ReferenceEquals(clusters[k].Look, look)) w += clusters[k].Advance;
                else break;
            }
            if (look.Back is { } back) line.Fields.Add((x, w, back));
            if (look.Jump is not null) line.Underlines.Add((x, w, look.Size, look.Color));
        }
        return line;
    }

    /// <summary>Puts a line on the page at the current height and moves below it.</summary>
    private void Put(Line line, double x)
    {
        x += line.Indent;
        foreach (var (fx, fw, color) in line.Fields)
            page.Items.Add(new BoxItem { X = x + fx, Y = y + line.Height * 0.08, Width = fw, Height = line.Height * 0.84, Color = color });
        foreach (var piece in line.Pieces)
        {
            piece.X += x;
            piece.Baseline = y + line.Ascent;
            piece.Top = y;
            piece.Bottom = y + line.Height;
            page.Items.Add(piece);
        }
        // A link is known by more than its colour.
        foreach (var (ux, uw, size, color) in line.Underlines)
            page.Items.Add(new RuleItem { X = x + ux, Y = y + line.Ascent + size * 0.12, Width = uw, Thickness = size * 0.05, Color = color, Artifact = "Layout" });
        y += line.Height;
    }

    // ---- the foot of every page ------------------------------------------------------------------

    private void Footers(string footer, string of)
    {
        int count = result.Pages.Count;
        for (int p = 0; p < count; p++)
        {
            page = result.Pages[p];
            var para = new Para(new Run(footer + (p + 1).ToString(CultureInfo.InvariantCulture) + of + count.ToString(CultureInfo.InvariantCulture))) { Size = 8, Color = Paper.Muted };
            var lines = Lines(Shape(para, null, artifact: "Footer"), PageWidth - MarginLeft - MarginRight, 1.2);
            if (lines.Count == 0) continue;
            y = FooterTop;
            page.Items.Add(new RuleItem { X = MarginLeft, Y = FooterTop - 5, Width = PageWidth - MarginLeft - MarginRight, Thickness = 0.5, Color = Paper.Rule, Artifact = "Footer" });
            Put(lines[0], MarginLeft);
        }
    }
}

/// <summary>The report could not be written; the message says why, in plain words.</summary>
public sealed class ReportException : Exception
{
    public ReportException(string message) : base(message) { }
    public ReportException(string message, Exception inner) : base(message, inner) { }
}
