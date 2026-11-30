using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AccessibleDocWriter.Core.Fonts;
using AccessibleDocWriter.Core.Images;
using AccessibleDocWriter.Core.Layout;
using AccessibleDocWriter.Core.Model;

namespace AccessibleDocWriter.Core.Pdf;

/// <summary>What a written PDF consists of, for a line of diagnosis after saving.</summary>
/// <param name="Pages">Pages written.</param>
/// <param name="Fonts">The fonts embedded, as "Segoe UI" or "Segoe UI Bold".</param>
/// <param name="Links">Clickable areas (a link that wraps has one per line).</param>
/// <param name="Figures">Pictures with an alternative text.</param>
/// <param name="Notes">What is not exactly as the style sheet asks.</param>
public sealed record PdfReport(int Pages, IReadOnlyList<string> Fonts, int Links, int Figures, IReadOnlyList<string> Notes);

/// <summary>
/// Assembles a laid-out document into one PDF 1.7 file that is PDF/UA-1 and PDF/A-2a at once:
/// - every piece of text and every picture is either tagged content of the structure tree or
///   marked as an artifact (header, footer, a link's underline); nothing is left unmarked;
/// - the structure tree is built in reading order from the standard types only (Document, H1–H6,
///   P, L, LI, Lbl, LBody, Figure, Link, Span), so it needs no role map;
/// - links are annotations tied to their Link element, with a description;
/// - fonts are embedded, reduced to the glyphs used, with the text every glyph stands for;
/// - the catalog carries the language, the "show the title" preference, the XMP packet with both
///   conformance marks, and an sRGB output intent.
/// Given the same document, fonts and date, the bytes are the same.
/// </summary>
internal sealed class TaggedPdfWriter
{
    /// <summary>The slant of an imitated italic: about 12 degrees.</summary>
    private const double Slant = 0.2126;

    private readonly LayoutResult layout;
    private readonly PdfMetadata meta;
    private readonly List<byte[]?> objects = [null]; // index = object number; 0 is the free head
    private readonly Dictionary<FontFace, FontUse> fonts = new(ReferenceEqualityComparer.Instance);
    private readonly List<FontFace> fontOrder = [];
    private readonly Dictionary<DocImage, (string Name, int Object)> images = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, (string Name, int Object)> imagesByContent = new(StringComparer.Ordinal);
    private readonly Dictionary<StructNode, Element> elements = new(ReferenceEqualityComparer.Instance);
    private readonly List<Element> elementOrder = [];
    private readonly List<(int Key, int Object)> annotationParents = [];

    private int structTreeRoot;
    private int linkCount;
    private int figureCount;

    private sealed class FontUse(int index)
    {
        public int Index { get; } = index;
        public SortedDictionary<ushort, int> Widths { get; } = [];
        public SortedDictionary<ushort, string> Unicode { get; } = [];
    }

    /// <summary>A structure element once it is part of the tree: its object, its children in reading order, its first page.</summary>
    private sealed class Element(StructNode node, int number)
    {
        public StructNode Node { get; } = node;
        public int Number { get; } = number;
        public List<string> Kids { get; } = [];
        public int Page { get; set; } = -1;
    }

    private TaggedPdfWriter(LayoutResult layout, PdfMetadata meta)
    {
        this.layout = layout;
        this.meta = meta;
    }

    public static (byte[] Pdf, PdfReport Report) Write(Document document, LayoutResult layout, string producer, DateTimeOffset? created)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layout);
        var meta = new PdfMetadata(Clean(document.Title), Clean(document.Author), Clean(document.Description), Clean(document.Keywords),
            document.Language, Clean(producer), created);
        var writer = new TaggedPdfWriter(layout, meta);
        byte[] pdf = writer.Build();
        var names = writer.fontOrder.Select(f => f.Family + (f.Bold ? " Bold" : string.Empty) + (f.Italic ? " Italic" : string.Empty)).ToList();
        return (pdf, new PdfReport(layout.Pages.Count, names, writer.linkCount, writer.figureCount, layout.Notes.ToList()));
    }

    /// <summary>Metadata is one line of plain text: line ends become spaces, control characters go.</summary>
    private static string Clean(string? text)
    {
        var sb = new StringBuilder();
        foreach (char c in text ?? string.Empty)
        {
            sb.Append(c is '\r' or '\n' or '\t' ? ' ' : c);
        }

        return new string(sb.ToString().Where(c => !char.IsControl(c)).ToArray()).Trim();
    }

    private int Reserve()
    {
        objects.Add(null);
        return objects.Count - 1;
    }

    private void Set(int number, string body) => objects[number] = PdfFormat.Bytes(body);

    private static string Ref(int number) => PdfFormat.Int(number) + " 0 R";

    // ── Assembly ─────────────────────────────────────────────────────────────

    private byte[] Build()
    {
        int catalog = Reserve(), pages = Reserve(), resources = Reserve(), info = Reserve();
        structTreeRoot = Reserve();
        var pageRefs = new int[layout.Pages.Count];
        for (int i = 0; i < pageRefs.Length; i++)
        {
            pageRefs[i] = Reserve();
        }

        Attach(layout.Root); // the Document element exists even in an empty document

        // Content first: drawing decides which fonts, glyphs, pictures and structure elements exist.
        var parentArrays = new List<(int Page, int Object)>();
        var kids = new StringBuilder();
        for (int p = 0; p < layout.Pages.Count; p++)
        {
            var (content, tagged, annotations) = DrawPage(p, pageRefs);
            int contentNumber = Reserve();
            objects[contentNumber] = StreamObject(string.Empty, content);

            var page = new StringBuilder();
            page.Append("<< /Type /Page /Parent ").Append(Ref(pages))
                .Append(" /MediaBox [0 0 ").Append(PdfFormat.Num(layout.PageWidth)).Append(' ').Append(PdfFormat.Num(layout.PageHeight)).Append(']')
                .Append(" /Resources ").Append(Ref(resources)).Append(" /Contents ").Append(Ref(contentNumber)).Append(" /Tabs /S");
            if (tagged.Count > 0)
            {
                int array = Reserve();
                Set(array, "[" + string.Join(' ', tagged.Select(n => Ref(elements[n].Number))) + "]");
                parentArrays.Add((p, array));
                page.Append(" /StructParents ").Append(PdfFormat.Int(p));
            }

            if (annotations.Count > 0)
            {
                page.Append(" /Annots [").Append(string.Join(' ', annotations.Select(Ref))).Append(']');
            }

            Set(pageRefs[p], page.Append(" >>").ToString());
            kids.Append(kids.Length > 0 ? " " : string.Empty).Append(Ref(pageRefs[p]));
        }

        Set(pages, $"<< /Type /Pages /Kids [{kids}] /Count {PdfFormat.Int(layout.Pages.Count)} >>");
        Set(resources, Resources(WriteFonts()));
        WriteStructure(pageRefs, parentArrays);

        int outlines = layout.Outline.Count > 0 ? Outlines(pageRefs) : 0;
        int metadata = Reserve();
        byte[] xmp = Xmp.Build(meta);
        objects[metadata] = Concat(PdfFormat.Bytes($"<< /Type /Metadata /Subtype /XML /Length {PdfFormat.Int(xmp.Length)} >>\nstream\n"), xmp, PdfFormat.Bytes("\nendstream"));

        int profile = Reserve(), intent = Reserve();
        objects[profile] = StreamObject("/N 3", SrgbProfile.Bytes);
        Set(intent, "<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier " + PdfFormat.AsciiLiteral(SrgbProfile.Name) +
                    " /Info " + PdfFormat.AsciiLiteral(SrgbProfile.Name) + " /DestOutputProfile " + Ref(profile) + " >>");

        Set(catalog, "<< /Type /Catalog /Pages " + Ref(pages) + " /MarkInfo << /Marked true >> /Lang " + PdfFormat.TextString(meta.Language) +
                     " /StructTreeRoot " + Ref(structTreeRoot) + " /ViewerPreferences << /DisplayDocTitle true >> /Metadata " + Ref(metadata) +
                     " /OutputIntents [" + Ref(intent) + "]" +
                     (outlines > 0 ? " /Outlines " + Ref(outlines) + " /PageMode /UseOutlines" : string.Empty) + " >>");

        var dictionary = new StringBuilder("<< /Title ").Append(PdfFormat.TextString(meta.Title));
        if (meta.Author.Length > 0)
        {
            dictionary.Append(" /Author ").Append(PdfFormat.TextString(meta.Author));
        }

        if (meta.Description.Length > 0)
        {
            dictionary.Append(" /Subject ").Append(PdfFormat.TextString(meta.Description));
        }

        if (meta.Keywords.Length > 0)
        {
            dictionary.Append(" /Keywords ").Append(PdfFormat.TextString(meta.Keywords));
        }

        dictionary.Append(" /Creator ").Append(PdfFormat.TextString(meta.Producer)).Append(" /Producer ").Append(PdfFormat.TextString(meta.Producer));
        if (meta.Created is { } created)
        {
            string date = PdfFormat.AsciiLiteral(Xmp.PdfDate(created));
            dictionary.Append(" /CreationDate ").Append(date).Append(" /ModDate ").Append(date);
        }

        Set(info, dictionary.Append(" >>").ToString());
        return Serialize(catalog, info);
    }

    // ── Structure ────────────────────────────────────────────────────────────

    /// <summary>
    /// The element for a node, hung into the tree on first use: under its parent, after whatever
    /// the parent already holds. First use is first content, so the tree follows the reading order.
    /// </summary>
    private Element Attach(StructNode node)
    {
        if (elements.TryGetValue(node, out var element))
        {
            return element;
        }

        var parent = node.Parent is null ? null : Attach(node.Parent);
        element = new Element(node, Reserve());
        elements[node] = element;
        elementOrder.Add(element);
        parent?.Kids.Add(Ref(element.Number));

        // A footnote is read right after the block that refers to it: it takes its place in the structure
        // when its reference does, though its text is drawn later, at the bottom of the page.
        if (node.Target is { } note)
        {
            Attach(note);
        }

        return element;
    }

    /// <summary>Records that a node has content on a page; the first such page is the element's own.</summary>
    private Element Touch(StructNode node, int page)
    {
        var element = Attach(node);
        for (var e = element; e is not null && e.Page < 0; e = e.Node.Parent is null ? null : elements[e.Node.Parent])
        {
            e.Page = page;
        }

        return element;
    }

    private void WriteStructure(int[] pageRefs, List<(int Page, int Object)> parentArrays)
    {
        foreach (var element in elementOrder)
        {
            var node = element.Node;
            var sb = new StringBuilder("<< /Type /StructElem /S ").Append(PdfFormat.Name(node.Type))
                .Append(" /P ").Append(Ref(node.Parent is null ? structTreeRoot : elements[node.Parent].Number));
            if (element.Page >= 0)
            {
                sb.Append(" /Pg ").Append(Ref(pageRefs[element.Page]));
            }

            sb.Append(" /K [").Append(string.Join(' ', element.Kids)).Append(']');
            if (node.Language is not null)
            {
                sb.Append(" /Lang ").Append(PdfFormat.TextString(node.Language));
            }

            if (node.Id is not null)
            {
                sb.Append(" /ID ").Append(PdfFormat.TextString(node.Id));
            }

            if (node.Type == "Figure")
            {
                sb.Append(" /Alt ").Append(PdfFormat.TextString(node.Alt ?? string.Empty));
                if (node.BBox is { Length: 4 } box)
                {
                    sb.Append(" /A << /O /Layout /Placement /Block /BBox [").Append(string.Join(' ', box.Select(PdfFormat.Num))).Append("] >>");
                }
            }
            else if (node.Scope is not null)
            {
                // A header cell says what it names: its column, its row, or both where the two meet.
                sb.Append(" /A << /O /Table /Scope ").Append(PdfFormat.Name(node.Scope)).Append(" >>");
            }
            else if (node.ListNumbering is not null)
            {
                sb.Append(" /A << /O /List /ListNumbering ").Append(PdfFormat.Name(node.ListNumbering)).Append(" >>");
            }
            else if (node.Type == "Note" && node.Parent?.Type != "LBody")
            {
                // A note is an inline element by nature. Standing beside its paragraph it is a block, and has
                // to say so, or a reader's software may not present it (14.8.5.4.2, Placement).
                sb.Append(" /A << /O /Layout /Placement /Block >>");
            }

            Set(element.Number, sb.Append(" >>").ToString());
        }

        // The parent tree: for every page the elements its marked content belongs to, by content number;
        // for every link annotation its Link element.
        var numbers = new StringBuilder();
        foreach (var (page, array) in parentArrays)
        {
            numbers.Append(PdfFormat.Int(page)).Append(' ').Append(Ref(array)).Append(' ');
        }

        foreach (var (key, element) in annotationParents)
        {
            numbers.Append(PdfFormat.Int(key)).Append(' ').Append(Ref(element)).Append(' ');
        }

        int parentTree = Reserve();
        Set(parentTree, "<< /Nums [" + numbers.ToString().TrimEnd() + "] >>");
        // Elements with an identifier (the footnotes) are listed by it, in the identifiers' byte order (7.9.6, 14.7.2).
        var named = elementOrder.Where(e => e.Node.Id is not null).OrderBy(e => e.Node.Id, StringComparer.Ordinal).ToList();
        string idTree = named.Count == 0
            ? string.Empty
            : " /IDTree << /Names [" + string.Join(' ', named.Select(e => PdfFormat.TextString(e.Node.Id!) + " " + Ref(e.Number))) + "] >>";
        Set(structTreeRoot, "<< /Type /StructTreeRoot /K [" + Ref(elements[layout.Root].Number) + "] /ParentTree " + Ref(parentTree) +
                            " /ParentTreeNextKey " + PdfFormat.Int(layout.Pages.Count + annotationParents.Count) + idTree + " >>");
    }

    // ── Pages ────────────────────────────────────────────────────────────────

    private (byte[] Content, List<StructNode> Tagged, List<int> Annotations) DrawPage(int pageIndex, int[] pageRefs)
    {
        var page = layout.Pages[pageIndex];
        var content = new PdfContentBuilder();
        var tagged = new List<StructNode>(); // index = marked-content number on this page
        var annotations = new List<int>();
        var underlines = new List<(double X, double Y, double Width, double Height, Rgb Color)>();
        double height = layout.PageHeight;

        // What is open: a structure node's content, an artifact, or nothing.
        StructNode? openNode = null;
        string? openArtifact = null;
        bool open = false;
        void Close()
        {
            if (open)
            {
                content.EndMarkedContent();
                open = false;
                openNode = null;
                openArtifact = null;
            }
        }

        void Open(PageItem item)
        {
            if (open && ReferenceEquals(openNode, item.Node) && (item.Node is not null || openArtifact == item.Artifact))
            {
                return;
            }

            Close();
            if (item.Node is { } node)
            {
                Touch(node, pageIndex).Kids.Add($"<< /Type /MCR /Pg {Ref(pageRefs[pageIndex])} /MCID {PdfFormat.Int(tagged.Count)} >>");
                content.BeginTagged(node.Type, tagged.Count);
                tagged.Add(node);
            }
            else
            {
                content.BeginArtifact(item.Artifact);
            }

            open = true;
            openNode = item.Node;
            openArtifact = item.Artifact;
        }

        // A link's area: the pieces of one Link element that follow each other on one line.
        TextItem? linkStart = null;
        double linkRight = 0, linkTop = 0, linkBottom = 0;
        void CloseLink()
        {
            if (linkStart is null)
            {
                return;
            }

            int annotation = Reserve();
            int key = layout.Pages.Count + annotationParents.Count;
            var element = Touch(linkStart.Node!, pageIndex);
            element.Kids.Add($"<< /Type /OBJR /Obj {Ref(annotation)} /Pg {Ref(pageRefs[pageIndex])} >>");
            annotationParents.Add((key, element.Number));
            Set(annotation, "<< /Type /Annot /Subtype /Link /Rect [" +
                            $"{PdfFormat.Num(linkStart.X)} {PdfFormat.Num(height - linkBottom)} {PdfFormat.Num(linkRight)} {PdfFormat.Num(height - linkTop)}] " +
                            $"/Border [0 0 0] /F 4 /P {Ref(pageRefs[pageIndex])} /StructParent {PdfFormat.Int(key)} " +
                            $"/Contents {PdfFormat.TextString(linkStart.LinkDescription ?? linkStart.LinkUri ?? string.Empty)} " +
                            (linkStart.Jump?.Place is { } place
                                // A footnote's number leads to its note: a place in this file.
                                ? $"/Dest [{Ref(pageRefs[place.Page])} /XYZ {PdfFormat.Num(place.X)} {PdfFormat.Num(height - place.Top)} null] >>"
                                : $"/A << /Type /Action /S /URI /URI {PdfFormat.AsciiLiteral(linkStart.LinkUri ?? string.Empty)} >> >>"));
            annotations.Add(annotation);
            linkCount++;
            linkStart = null;
        }

        // What lies behind the text is drawn before it: the colours of a table's cells and the lines between its rows.
        if (page.Items.Any(i => i is BoxItem))
        {
            content.BeginArtifact(null);
            foreach (var box in page.Items.OfType<BoxItem>())
            {
                content.SetFillRgb(box.Color.R / 255.0, box.Color.G / 255.0, box.Color.B / 255.0)
                    .Rectangle(box.X, height - box.Y - box.Height, box.Width, box.Height).Fill(evenOdd: false);
            }

            content.EndMarkedContent();
        }

        foreach (var item in page.Items)
        {
            if (item is ImageItem image)
            {
                CloseLink();
                Close();
                Open(image);
                content.DrawImage(ImageName(image), image.X, height - image.Y - image.Height, image.Width, image.Height);
                Close();
                if (image.Node is not null)
                {
                    figureCount++;
                }

                continue;
            }

            if (item is BoxItem)
            {
                continue; // drawn first, behind everything (see above)
            }

            if (item is MarkItem mark)
            {
                // An element without content, such as an empty cell: it takes its place in the structure.
                if (mark.Node is not null)
                {
                    Touch(mark.Node, pageIndex);
                }

                continue;
            }

            if (item is RuleItem rule)
            {
                // The line above the footnotes is drawn with the other lines, as layout that is not read.
                underlines.Add((rule.X, height - rule.Y - rule.Thickness, rule.Width, rule.Thickness, rule.Color));
                continue;
            }

            var text = (TextItem)item;
            if (text.Glyphs.Count == 0)
            {
                continue;
            }

            bool leads = text.LinkUri is not null || text.Jump?.Place is not null;
            bool continues = linkStart is not null && ReferenceEquals(text.Node, linkStart.Node) && leads
                && Math.Abs(text.Baseline - linkStart.Baseline) < 0.01 && Math.Abs(text.X - linkRight) < 0.01;
            if (!continues)
            {
                CloseLink();
            }

            Open(text);
            DrawText(content, text, height);
            if (!leads)
            {
                continue;
            }

            if (linkStart is null)
            {
                linkStart = text;
                linkTop = text.Top;
                linkBottom = text.Bottom;
            }

            linkRight = text.X + text.Width;
            linkTop = Math.Min(linkTop, text.Top);
            linkBottom = Math.Max(linkBottom, text.Bottom);
            if (text.LinkUri is not null)
            {
                // A footnote's number is known by being raised; only links that leave the file are underlined.
                underlines.Add((text.X, height - text.Baseline - text.Size * 0.14, text.Width, text.Size * 0.06, text.Color));
            }
        }

        CloseLink();
        Close();

        // Underlines are decoration: drawn after the text, outside every tag.
        if (underlines.Count > 0)
        {
            content.BeginArtifact(null);
            foreach (var u in underlines)
            {
                content.SetFillRgb(u.Color.R / 255.0, u.Color.G / 255.0, u.Color.B / 255.0).Rectangle(u.X, u.Y, u.Width, u.Height).Fill(evenOdd: false);
            }

            content.EndMarkedContent();
        }

        return (content.ToBytes(), tagged, annotations);
    }

    private void DrawText(PdfContentBuilder content, TextItem text, double pageHeight)
    {
        if (!fonts.TryGetValue(text.Face, out var font))
        {
            font = new FontUse(fontOrder.Count);
            fonts[text.Face] = font;
            fontOrder.Add(text.Face);
        }

        double r = text.Color.R / 255.0, g = text.Color.G / 255.0, b = text.Color.B / 255.0;
        if (text.FakeBold)
        {
            // Filled and outlined: the outline's width is the extra weight. Kept inside q … Q, since the mode outlives the text object.
            content.SaveState().SetStrokeRgb(r, g, b).SetLineWidth(text.Size / 30);
        }

        content.BeginText().SetFillRgb(r, g, b).SetFont("F" + PdfFormat.Int(font.Index + 1), text.Size);
        if (text.FakeBold)
        {
            content.SetTextRenderMode(2);
        }

        content.SetTextMatrix(1, 0, text.FakeItalic ? Slant : 0, 1, text.X, pageHeight - text.Baseline);

        // Glyphs whose text the font's glyph-to-text table gives are shown in runs; one that stands for
        // other text than the table says (two characters sharing a glyph) is wrapped to say so.
        var plain = new List<ushort>();
        void Flush()
        {
            if (plain.Count > 0)
            {
                content.ShowGlyphs(plain);
                plain = [];
            }
        }

        for (int i = 0; i < text.Glyphs.Count; i++)
        {
            ushort glyph = text.Glyphs[i];
            string characters = text.Texts[i];
            font.Widths[glyph] = text.Face.AdvanceOf(glyph);
            if (!font.Unicode.TryGetValue(glyph, out var known))
            {
                font.Unicode[glyph] = known = characters;
            }

            if (known == characters)
            {
                plain.Add(glyph);
                continue;
            }

            Flush();
            content.BeginActualText(characters).ShowGlyphs([glyph]).EndMarkedContent();
        }

        Flush();
        content.EndText();
        if (text.FakeBold)
        {
            content.RestoreState();
        }
    }

    // ── Pictures ─────────────────────────────────────────────────────────────

    private string ImageName(ImageItem item)
    {
        if (images.TryGetValue(item.Source, out var known))
        {
            return known.Name;
        }

        // The same picture file used twice (in the header and in the text, or chosen twice) is written once:
        // pictures are told apart by what is in the file.
        string content = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(item.Source.Svg ?? item.Source.Data));
        if (imagesByContent.TryGetValue(content, out var same))
        {
            images[item.Source] = same;
            return same.Name;
        }

        string name = "Im" + PdfFormat.Int(imagesByContent.Count + 1);
        if (item.Source.Svg is { } svg && Svg.SvgReader.Read(svg).Drawing is { } drawing)
        {
            // An SVG is drawn as its outlines, in a form placed exactly as a picture would be.
            int form = new SvgPdf(Reserve, (n, body) => objects[n] = body).Write(drawing);
            images[item.Source] = imagesByContent[content] = (name, form);
            return name;
        }

        var pixels = item.Pixels;
        int number = Reserve();
        string head = $"/Type /XObject /Subtype /Image /Width {PdfFormat.Int(pixels.Width)} /Height {PdfFormat.Int(pixels.Height)} " +
                      $"/ColorSpace {(pixels.Channels == 1 ? "/DeviceGray" : "/DeviceRGB")} /BitsPerComponent 8";
        if (pixels.Jpeg is { } jpeg)
        {
            // A PDF shows JPEG data as it is: the file goes in unchanged, never compressed a second time.
            objects[number] = Concat(PdfFormat.Bytes($"<< {head} /Filter /DCTDecode /Length {PdfFormat.Int(jpeg.Length)} >>\nstream\n"), jpeg, PdfFormat.Bytes("\nendstream"));
        }
        else
        {
            if (pixels.Alpha is { } alpha)
            {
                int mask = Reserve();
                objects[mask] = StreamObject($"/Type /XObject /Subtype /Image /Width {PdfFormat.Int(pixels.Width)} /Height {PdfFormat.Int(pixels.Height)} " +
                                             "/ColorSpace /DeviceGray /BitsPerComponent 8", alpha);
                head += " /SMask " + Ref(mask);
            }

            objects[number] = StreamObject(head, pixels.Pixels!);
        }

        images[item.Source] = imagesByContent[content] = (name, number);
        return name;
    }

    // ── Fonts and resources ──────────────────────────────────────────────────

    /// <summary>Type0 → CIDFont → FontDescriptor → font program, plus the glyph-to-text table, for every font used.</summary>
    private List<int> WriteFonts()
    {
        var refs = new List<int>();
        var programs = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var face in fontOrder)
        {
            var use = fonts[face];
            var (program, isSubset) = face.ProgramFor(use.Widths.Keys);
            var data = new PdfFontData
            {
                BaseName = face.PostScriptName,
                FontProgram = program,
                IsSubset = isSubset,
                Widths = use.Widths,
                Unicode = use.Unicode,
                Ascent = (int)Math.Round(face.Ascent * 1000.0 / face.UnitsPerEm),
                Descent = -(int)Math.Round(face.Descent * 1000.0 / face.UnitsPerEm),
                CapHeight = (int)Math.Round(face.CapHeight * 1000.0 / face.UnitsPerEm),
            };

            int type0 = Reserve(), cid = Reserve(), descriptor = Reserve(), toUnicode = Reserve();
            string key = Convert.ToHexString(SHA256.HashData(program));
            bool shared = programs.TryGetValue(key, out int file);
            if (!shared)
            {
                file = Reserve();
                programs[key] = file;
            }

            refs.Add(type0);
            var tt = TrueTypeFile.Parse(program);
            string name = PdfFormat.Name((isSubset ? SubsetTag(data) + "+" : string.Empty) + data.BaseName);
            double k = 1000.0 / tt.UnitsPerEm;
            Set(type0, $"<< /Type /Font /Subtype /Type0 /BaseFont {name} /Encoding /Identity-H /DescendantFonts [{Ref(cid)}] /ToUnicode {Ref(toUnicode)} >>");
            Set(cid, $"<< /Type /Font /Subtype {(tt.IsCff ? "/CIDFontType0" : "/CIDFontType2")} /BaseFont {name} " +
                     "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> " +
                     $"/FontDescriptor {Ref(descriptor)} /DW 1000 /W {PdfFontEncoding.BuildWidthsArray(data.Widths)}" +
                     (tt.IsCff ? string.Empty : " /CIDToGIDMap /Identity") + " >>");
            Set(descriptor, $"<< /Type /FontDescriptor /FontName {name} /Flags {(face.Italic ? "68" : "4")} " +
                            $"/FontBBox [{PdfFormat.Num(tt.XMin * k)} {PdfFormat.Num(tt.YMin * k)} {PdfFormat.Num(tt.XMax * k)} {PdfFormat.Num(tt.YMax * k)}] " +
                            $"/ItalicAngle {(face.Italic ? "-12" : "0")} /Ascent {PdfFormat.Int(data.Ascent)} /Descent {PdfFormat.Int(data.Descent)} " +
                            $"/CapHeight {PdfFormat.Int(data.CapHeight)} /StemV {(face.Bold ? "120" : "80")} " +
                            $"{(tt.IsCff ? "/FontFile3" : "/FontFile2")} {Ref(file)} >>");
            if (!shared)
            {
                objects[file] = StreamObject(tt.IsCff ? "/Subtype /OpenType" : $"/Length1 {PdfFormat.Int(program.Length)}", program);
            }

            objects[toUnicode] = StreamObject(string.Empty, PdfFormat.Bytes(PdfFontEncoding.BuildToUnicodeCMap(data.Unicode)));
        }

        return refs;
    }

    private string Resources(List<int> fontRefs)
    {
        var sb = new StringBuilder("<<");
        if (fontRefs.Count > 0)
        {
            sb.Append(" /Font <<");
            for (int i = 0; i < fontRefs.Count; i++)
            {
                sb.Append(" /F").Append(PdfFormat.Int(i + 1)).Append(' ').Append(Ref(fontRefs[i]));
            }

            sb.Append(" >>");
        }

        if (imagesByContent.Count > 0)
        {
            sb.Append(" /XObject <<");
            foreach (var (name, number) in imagesByContent.Values.OrderBy(v => v.Object))
            {
                sb.Append(' ').Append(PdfFormat.Name(name)).Append(' ').Append(Ref(number));
            }

            sb.Append(" >>");
        }

        return sb.Append(" >>").ToString();
    }

    // ── Bookmarks ────────────────────────────────────────────────────────────

    /// <summary>The bookmark tree (§12.3.3): every heading, nested by its level. Returns the root's number.</summary>
    private int Outlines(int[] pageRefs)
    {
        var entries = layout.Outline;
        int root = Reserve();
        var numbers = entries.Select(_ => Reserve()).ToArray();
        var parent = new int[entries.Count];
        var stack = new Stack<int>();
        for (int i = 0; i < entries.Count; i++)
        {
            while (stack.Count > 0 && entries[stack.Peek()].Level >= entries[i].Level)
            {
                stack.Pop();
            }

            parent[i] = stack.Count > 0 ? stack.Peek() : -1;
            stack.Push(i);
        }

        List<int> Children(int of) => Enumerable.Range(0, entries.Count).Where(i => parent[i] == of).ToList();
        int Descendants(int of) => Children(of).Sum(c => 1 + Descendants(c));

        for (int i = 0; i < entries.Count; i++)
        {
            var siblings = Children(parent[i]);
            int at = siblings.IndexOf(i);
            var children = Children(i);
            var sb = new StringBuilder("<< /Title ").Append(PdfFormat.TextString(entries[i].Title.Length > 0 ? entries[i].Title : "…"))
                .Append(" /Parent ").Append(Ref(parent[i] < 0 ? root : numbers[parent[i]]));
            if (at > 0)
            {
                sb.Append(" /Prev ").Append(Ref(numbers[siblings[at - 1]]));
            }

            if (at < siblings.Count - 1)
            {
                sb.Append(" /Next ").Append(Ref(numbers[siblings[at + 1]]));
            }

            if (children.Count > 0)
            {
                sb.Append(" /First ").Append(Ref(numbers[children[0]])).Append(" /Last ").Append(Ref(numbers[children[^1]]))
                  .Append(" /Count ").Append(PdfFormat.Int(Descendants(i)));
            }

            double top = layout.PageHeight - Math.Max(0, entries[i].Top - 6);
            sb.Append(" /Dest [").Append(Ref(pageRefs[entries[i].Page])).Append(" /XYZ 0 ").Append(PdfFormat.Num(top)).Append(" null] >>");
            Set(numbers[i], sb.ToString());
        }

        var top0 = Children(-1);
        Set(root, $"<< /Type /Outlines /First {Ref(numbers[top0[0]])} /Last {Ref(numbers[top0[^1]])} /Count {PdfFormat.Int(entries.Count)} >>");
        return root;
    }

    // ── The file ─────────────────────────────────────────────────────────────

    private byte[] Serialize(int catalog, int info)
    {
        using var ms = new MemoryStream();
        void W(string s)
        {
            var b = PdfFormat.Bytes(s);
            ms.Write(b, 0, b.Length);
        }

        W("%PDF-1.7\n");
        ms.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        var offsets = new long[objects.Count];
        for (int n = 1; n < objects.Count; n++)
        {
            var body = objects[n] ?? throw new InvalidOperationException($"PDF object {n} was reserved but never written.");
            offsets[n] = ms.Position;
            W($"{PdfFormat.Int(n)} 0 obj\n");
            ms.Write(body, 0, body.Length);
            W("\nendobj\n");
        }

        byte[] id = SHA256.HashData(ms.GetBuffer().AsSpan(0, (int)ms.Length))[..16];
        long xref = ms.Position;
        var sb = new StringBuilder();
        sb.Append("xref\n0 ").Append(PdfFormat.Int(objects.Count)).Append('\n');
        sb.Append("0000000000 65535 f\r\n");
        for (int n = 1; n < objects.Count; n++)
        {
            sb.Append(offsets[n].ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n\r\n");
        }

        string hexId = PdfFormat.Hex(id);
        sb.Append("trailer\n<< /Size ").Append(PdfFormat.Int(objects.Count))
          .Append(" /Root ").Append(Ref(catalog)).Append(" /Info ").Append(Ref(info))
          .Append(" /ID [<").Append(hexId).Append("> <").Append(hexId).Append(">] >>\n")
          .Append("startxref\n").Append(PdfFormat.Int(xref)).Append("\n%%EOF\n");
        W(sb.ToString());
        return ms.ToArray();
    }

    /// <summary>Stream object with FlateDecode (zlib, §7.4.4). <paramref name="extraEntries"/> go into the dictionary.</summary>
    internal static byte[] StreamObject(string extraEntries, byte[] data)
    {
        using var packedStream = new MemoryStream();
        using (var z = new ZLibStream(packedStream, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data, 0, data.Length);
        }

        byte[] packed = packedStream.ToArray();
        string dict = $"<< /Length {PdfFormat.Int(packed.Length)} /Filter /FlateDecode" + (extraEntries.Length > 0 ? " " + extraEntries : string.Empty) + " >>\nstream\n";
        return Concat(PdfFormat.Bytes(dict), packed, PdfFormat.Bytes("\nendstream"));
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        int at = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, at);
            at += part.Length;
        }

        return result;
    }

    /// <summary>Six uppercase letters derived from the font name and its glyph set (§9.6.4), so output stays the same.</summary>
    private static string SubsetTag(PdfFontData font)
    {
        var sb = new StringBuilder(font.BaseName);
        foreach (var gid in font.Widths.Keys)
        {
            sb.Append(',').Append(PdfFormat.Int(gid));
        }

        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        var tag = new char[6];
        for (int i = 0; i < 6; i++)
        {
            tag[i] = (char)('A' + h[i] % 26);
        }

        return new string(tag);
    }
}
