using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AccessibleDocWriter.Core.Svg;

/// <summary>
/// Reads the part of SVG that logos and pictograms are made of, without a library: paths,
/// rectangles, circles, ellipses, lines, polylines and polygons, in groups, with fill, stroke,
/// opacity, fill rule and transforms; linear and radial gradients; clip paths; and a plain blur
/// (a glow). Everything else makes the whole SVG refused, with the reason in plain words: text
/// (the font would be missing), masks, patterns, use, embedded images, style sheets, animation,
/// filters other than a blur, dashed lines. A picture that left parts out would look complete
/// and be wrong. Nothing outside the file is ever read. The reader grew out of CrawlerSuite's
/// SimpleSvg.
/// </summary>
public static class SvgReader
{
    /// <summary>Larger files are refused unread: a logo is a few kilobytes.</summary>
    public const int LargestFile = 4 * 1024 * 1024;

    private const int MostElements = 20000;

    /// <summary>
    /// A part that is faded, clipped or blurred as a whole is drawn on a sheet of its own, and a
    /// blurred one is then spread out: that takes time. A logo has a handful of these; a file with
    /// thousands would hold the app for minutes.
    /// </summary>
    private const int MostLayers = 200, MostBlurs = 24;

    /// <summary>A drawing's sides, in its own units: anything outside is a mistake or worse, and its numbers would not fit a PDF.</summary>
    private const double SmallestSide = 0.01, LargestSide = 100000, MostStretched = 1000;

    /// <summary>True when the bytes look like an SVG file: XML whose first element is svg.</summary>
    public static bool LooksLikeSvg(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        {
            data = data[3..];
        }

        string head = System.Text.Encoding.UTF8.GetString(data[..Math.Min(data.Length, 4096)]).TrimStart();
        return head.StartsWith('<') && Regex.IsMatch(head, @"<svg[\s>]", RegexOptions.CultureInvariant);
    }

    /// <summary>The drawing of an SVG file, or why it is not drawn.</summary>
    public static (SvgDrawing? Drawing, string Problem) Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length > LargestFile)
        {
            return (null, "The SVG is larger than 4 MB. A logo or pictogram is far smaller; this file is not read.");
        }

        XDocument doc;
        try
        {
            doc = Xml.XmlGuard.Load(data, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        }
        catch (XmlException ex)
        {
            return (null, "The SVG does not read as XML (" + ex.Message + ").");
        }

        var root = doc.Root;
        if (root is null || root.Name.LocalName != "svg")
        {
            return (null, "The file has no <svg> element.");
        }

        if (root.DescendantsAndSelf().Take(MostElements + 1).Count() > MostElements)
        {
            return (null, "The SVG has more than 20,000 elements; this file is not read.");
        }

        var problems = new SortedSet<string>(StringComparer.Ordinal);
        if (ViewBox(root, problems) is not { } box)
        {
            return (null, "The SVG gives neither a viewBox nor a width and height.");
        }

        if (!double.IsFinite(box.X) || !double.IsFinite(box.Y) || Math.Abs(box.X) > LargestSide || Math.Abs(box.Y) > LargestSide
            || !(box.W >= SmallestSide && box.W <= LargestSide) || !(box.H >= SmallestSide && box.H <= LargestSide)
            || box.W / box.H > MostStretched || box.H / box.W > MostStretched)
        {
            return (null, "The SVG's size is not one a picture can have (a side below 0.01 or above 100,000 units, or one side more than a thousand times the other).");
        }

        var run = new Run(root, problems);
        var top = new SvgGroup();
        run.Children(root, Inherited.Start, Matrix2.Identity, top.Children);
        var (layers, blurs) = Layers(top);
        if (layers > MostLayers || blurs > MostBlurs)
        {
            return (null, "The SVG has more faded, clipped or blurred parts than a logo or pictogram has (" +
                          (blurs > MostBlurs ? "more than 24 blurred" : "more than 200 in all") + "). Drawing it would take minutes; export it as PNG instead.");
        }

        if (problems.Count > 0)
        {
            return (null, "The SVG uses " + string.Join(", ", problems) + ". This app does not draw that, and a picture with parts left out would be wrong. Export it as PNG instead.");
        }

        return top.Children.Count == 0
            ? (null, "The SVG has no shapes.")
            : (new SvgDrawing { MinX = box.X, MinY = box.Y, Width = box.W, Height = box.H, Root = top }, string.Empty);
    }

    /// <summary>How many groups of the drawing need a sheet of their own, and how many of those are blurred.</summary>
    private static (int Layers, int Blurs) Layers(SvgGroup top)
    {
        int layers = 0, blurs = 0;
        var open = new Stack<SvgGroup>();
        open.Push(top);
        while (open.Count > 0)
        {
            var group = open.Pop();
            if (group.Opacity < 1 || group.Blur > 0 || group.Clips.Count > 0)
            {
                layers++;
                blurs += group.Blur > 0 ? 1 : 0;
            }

            foreach (var child in group.Children)
            {
                if (child is SvgGroup inner)
                {
                    open.Push(inner);
                }
            }
        }

        return (layers, blurs);
    }

    // ── What a shape inherits ────────────────────────────────────────────────

    /// <summary>A fill or stroke as written: a colour (with its own transparency), or the id of a gradient.</summary>
    private sealed record PaintSpec(byte R, byte G, byte B, double Alpha, string? Reference);

    private sealed record Inherited(PaintSpec? Fill, PaintSpec? Stroke, double StrokeWidth, bool EvenOdd, bool ClipEvenOdd, double FillOpacity, double StrokeOpacity, int LineCap, int LineJoin, double MiterLimit)
    {
        public static readonly Inherited Start = new(new PaintSpec(0, 0, 0, 1, null), null, 1, false, false, 1, 1, 0, 0, 4);
    }

    private sealed record GradientDef(bool Radial, bool BoxUnits, double[] Values, bool[] Percent, Matrix2 Transform, List<SvgStop> Stops, double Alpha);

    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal) { "title", "desc", "metadata", "namedview" };

    private static readonly HashSet<string> Shapes = new(StringComparer.Ordinal) { "path", "rect", "circle", "ellipse", "line", "polyline", "polygon" };

    private static readonly HashSet<string> Definitions = new(StringComparer.Ordinal) { "linearGradient", "radialGradient", "clipPath", "filter" };

    private static readonly Dictionary<string, string> Unsupported = new(StringComparer.Ordinal)
    {
        ["text"] = "text that is not converted to outlines", ["tspan"] = "text that is not converted to outlines", ["textPath"] = "text that is not converted to outlines",
        ["mask"] = "masks", ["pattern"] = "patterns", ["use"] = "re-used parts (use)", ["symbol"] = "symbols", ["image"] = "embedded images",
        ["style"] = "a style sheet (export with presentation attributes instead)", ["foreignObject"] = "foreign content", ["svg"] = "nested SVGs", ["marker"] = "markers",
        ["animate"] = "animation", ["animateTransform"] = "animation", ["animateMotion"] = "animation", ["set"] = "animation", ["switch"] = "switch",
        ["script"] = "scripts", ["a"] = "links",
    };

    private sealed class Run(XElement root, SortedSet<string> problems)
    {
        private readonly Dictionary<string, XElement> ids = root.Descendants()
            .Where(e => e.Attribute("id") is not null)
            .GroupBy(e => e.Attribute("id")!.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        private readonly Dictionary<string, GradientDef?> gradients = new(StringComparer.Ordinal);

        public void Children(XElement parent, Inherited inherited, Matrix2 matrix, List<SvgNode> target)
        {
            foreach (var child in parent.Elements())
            {
                string name = child.Name.LocalName;
                if (Ignored.Contains(name) || Definitions.Contains(name))
                {
                    continue; // gradients, clip paths and filters are read where they are used
                }

                if (name == "defs")
                {
                    foreach (var definition in child.Elements())
                    {
                        string kind = definition.Name.LocalName;
                        if (!Definitions.Contains(kind) && !Ignored.Contains(kind))
                        {
                            problems.Add(Unsupported.TryGetValue(kind, out var what) ? what : "definitions it does not know (<" + kind + ">)");
                        }
                    }

                    continue;
                }

                if (Unsupported.TryGetValue(name, out var reason))
                {
                    problems.Add(reason);
                    continue;
                }

                if (name != "g" && !Shapes.Contains(name))
                {
                    problems.Add("<" + name + ">");
                    continue;
                }

                Element(child, inherited, matrix, target);
            }
        }

        private void Element(XElement e, Inherited inherited, Matrix2 matrix, List<SvgNode> target)
        {
            var props = Props(e);
            if (props.GetValueOrDefault("display") == "none" || props.GetValueOrDefault("visibility") is "hidden" or "collapse")
            {
                return;
            }

            if (props.TryGetValue("mask", out var mask) && mask != "none")
            {
                problems.Add("masks");
            }

            if (props.TryGetValue("stroke-dasharray", out var dash) && dash != "none" && dash.Length > 0)
            {
                problems.Add("dashed lines");
            }

            if (props.TryGetValue("mix-blend-mode", out var blend) && blend != "normal")
            {
                problems.Add("blend modes");
            }

            var paint = PaintOf(props, inherited);
            var own = matrix * TransformOf(props.GetValueOrDefault("transform"));
            double opacity = Math.Clamp(Number(props, "opacity", 1), 0, 1);
            var clip = ClipOf(props.GetValueOrDefault("clip-path"), own);
            double blur = BlurOf(props.GetValueOrDefault("filter"), own);
            if (opacity <= 0)
            {
                return;
            }

            if (e.Name.LocalName == "g")
            {
                if (opacity < 1 || clip is not null || blur > 0)
                {
                    var group = new SvgGroup { Opacity = opacity, Blur = blur, Clips = clip is null ? [] : [clip] };
                    Children(e, paint, own, group.Children);
                    if (group.Children.Count > 0)
                    {
                        target.Add(group);
                    }
                }
                else
                {
                    Children(e, paint, own, target);
                }

                return;
            }

            var path = PathOf(e);
            if (path is null)
            {
                return;
            }

            var (fill, fillAlpha) = Resolve(paint.Fill, path);
            var (stroke, strokeAlpha) = paint.StrokeWidth > 0 ? Resolve(paint.Stroke, path) : (null, 1);
            if (fill is null && stroke is null)
            {
                return;
            }

            // One paint only: fading the shape is fading that paint. With both, the stroke lies over
            // the fill's edge, and only fading the two together as one picture looks right.
            bool together = opacity < 1 && fill is not null && stroke is not null;
            double each = together ? 1 : opacity;
            var shape = new SvgShape
            {
                Path = path,
                Transform = own,
                EvenOdd = paint.EvenOdd,
                Fill = fill,
                Stroke = stroke,
                FillOpacity = Math.Clamp(paint.FillOpacity * fillAlpha * each, 0, 1),
                StrokeOpacity = Math.Clamp(paint.StrokeOpacity * strokeAlpha * each, 0, 1),
                StrokeWidth = paint.StrokeWidth,
                LineCap = paint.LineCap,
                LineJoin = paint.LineJoin,
                MiterLimit = paint.MiterLimit,
            };
            if (together || clip is not null || blur > 0)
            {
                var group = new SvgGroup { Opacity = together ? opacity : 1, Blur = blur, Clips = clip is null ? [] : [clip] };
                group.Children.Add(shape);
                target.Add(group);
            }
            else
            {
                target.Add(shape);
            }
        }

        // ── Paint ────────────────────────────────────────────────────────────

        private static Dictionary<string, string> Props(XElement e)
        {
            var props = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var a in e.Attributes())
            {
                props[a.Name.LocalName] = a.Value.Trim();
            }

            if (props.TryGetValue("style", out var style))
            {
                foreach (var declaration in style.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    int colon = declaration.IndexOf(':', StringComparison.Ordinal);
                    if (colon > 0)
                    {
                        props[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
                    }
                }
            }

            return props;
        }

        private double Number(Dictionary<string, string> props, string key, double fallback)
        {
            if (!props.TryGetValue(key, out var value) || value.Length == 0 || value == "inherit")
            {
                return fallback;
            }

            bool percent = value.EndsWith('%');
            string text = percent ? value[..^1] : value.EndsWith("px", StringComparison.Ordinal) ? value[..^2] : value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n))
            {
                return percent ? n / 100 : n;
            }

            problems.Add("a value it cannot read (" + key + ": " + value + ")");
            return fallback;
        }

        private Inherited PaintOf(Dictionary<string, string> props, Inherited inherited)
        {
            PaintSpec? Colour(string key, PaintSpec? from)
            {
                if (!props.TryGetValue(key, out var value) || value.Length == 0 || value == "inherit")
                {
                    return from;
                }

                if (value.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
                {
                    int close = value.IndexOf(')', StringComparison.Ordinal);
                    string id = close > 4 ? value[4..close].Trim().Trim('"', '\'').TrimStart('#') : string.Empty;
                    return new PaintSpec(0, 0, 0, 1, id);
                }

                if (value is "none" or "transparent")
                {
                    return null;
                }

                // A colour left to the surroundings is black here: a document has no "current colour".
                return value == "currentColor" ? new PaintSpec(0, 0, 0, 1, null) : SvgColors.Parse(value) is { } c ? new PaintSpec(c.R, c.G, c.B, c.Alpha, null) : Unknown(value);
            }

            PaintSpec? Unknown(string value)
            {
                problems.Add("a colour it cannot read (" + value + ")");
                return null;
            }

            int Choice(string key, int from, params string[] names)
            {
                if (!props.TryGetValue(key, out var value) || value == "inherit")
                {
                    return from;
                }

                int at = Array.IndexOf(names, value);
                if (at < 0)
                {
                    problems.Add("a value it cannot read (" + key + ": " + value + ")");
                    return from;
                }

                return at;
            }

            return new Inherited(
                Colour("fill", inherited.Fill),
                Colour("stroke", inherited.Stroke),
                Math.Max(0, Number(props, "stroke-width", inherited.StrokeWidth)),
                Choice("fill-rule", inherited.EvenOdd ? 1 : 0, "nonzero", "evenodd") == 1,
                Choice("clip-rule", inherited.ClipEvenOdd ? 1 : 0, "nonzero", "evenodd") == 1,
                Math.Clamp(Number(props, "fill-opacity", inherited.FillOpacity), 0, 1),
                Math.Clamp(Number(props, "stroke-opacity", inherited.StrokeOpacity), 0, 1),
                Choice("stroke-linecap", inherited.LineCap, "butt", "round", "square"),
                Choice("stroke-linejoin", inherited.LineJoin, "miter", "round", "bevel"),
                Math.Max(1, Number(props, "stroke-miterlimit", inherited.MiterLimit)));
        }

        /// <summary>The paint a shape gets, with the transparency the paint itself brings.</summary>
        private (SvgPaint? Paint, double Alpha) Resolve(PaintSpec? spec, IReadOnlyList<PathSegment> path)
        {
            if (spec is null)
            {
                return (null, 1);
            }

            if (spec.Reference is null)
            {
                return (new SvgColor(spec.R, spec.G, spec.B), spec.Alpha);
            }

            if (Gradient(spec.Reference, 0) is not { } def)
            {
                return (null, 1);
            }

            if (def.Stops.Count == 1)
            {
                return (new SvgColor(def.Stops[0].R, def.Stops[0].G, def.Stops[0].B), def.Alpha);
            }

            var matrix = def.Transform;
            if (def.BoxUnits)
            {
                // The gradient is given in fractions of the shape's own box.
                if (SvgPathData.Bounds(path) is not { } box || box.MaxX - box.MinX <= 0 || box.MaxY - box.MinY <= 0)
                {
                    return (null, 1); // a shape without width or height takes no such gradient (SVG 1.1, 7.11)
                }

                matrix = new Matrix2(box.MaxX - box.MinX, 0, 0, box.MaxY - box.MinY, box.MinX, box.MinY) * matrix;
            }

            var v = def.Values;
            return def.Radial
                ? (new SvgGradient(true, v[3], v[4], v[0], v[1], v[2], matrix, def.Stops), def.Alpha)
                : (new SvgGradient(false, v[0], v[1], v[2], v[3], 0, matrix, def.Stops), def.Alpha);
        }

        private GradientDef? Gradient(string id, int depth)
        {
            if (gradients.TryGetValue(id, out var known))
            {
                return known;
            }

            GradientDef? made = null;
            if (!ids.TryGetValue(id, out var e) || e.Name.LocalName is not ("linearGradient" or "radialGradient"))
            {
                problems.Add(ids.TryGetValue(id, out var other) && other.Name.LocalName == "pattern" ? "patterns" : "a paint it cannot find (#" + id + ")");
            }
            else
            {
                made = ReadGradient(e, depth);
            }

            gradients[id] = made;
            return made;
        }

        private GradientDef? ReadGradient(XElement e, int depth)
        {
            // A gradient may take what it does not say itself from another one (Inkscape writes them so).
            GradientDef? basis = null;
            string? href = e.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value.Trim();
            if (!string.IsNullOrEmpty(href))
            {
                if (!href.StartsWith('#') || depth > 8)
                {
                    problems.Add("a gradient that refers outside the file");
                    return null;
                }

                string target = href[1..];
                basis = ids.TryGetValue(target, out var other) && other != e ? ReadGradient(other, depth + 1) : null;
            }

            bool radial = e.Name.LocalName == "radialGradient";
            var props = Props(e);
            if (props.TryGetValue("spreadMethod", out var spread) && spread != "pad")
            {
                problems.Add("repeating gradients");
            }

            bool boxUnits = props.TryGetValue("gradientUnits", out var units) ? units != "userSpaceOnUse" : basis?.BoxUnits ?? true;
            var transform = props.TryGetValue("gradientTransform", out var gt) ? TransformOf(gt) : basis?.Transform ?? Matrix2.Identity;

            string[] names = radial ? ["cx", "cy", "r", "fx", "fy"] : ["x1", "y1", "x2", "y2"];
            double[] defaults = radial ? [0.5, 0.5, 0.5, double.NaN, double.NaN] : [0, 0, 1, 0];
            var values = new double[names.Length];
            var percent = new bool[names.Length];
            bool sameKind = basis is not null && basis.Radial == radial;
            bool wholePicture = false; // a value that would mean "per cent of the whole picture"
            for (int i = 0; i < names.Length; i++)
            {
                if (props.TryGetValue(names[i], out var text))
                {
                    percent[i] = text.EndsWith('%');
                    values[i] = Number(props, names[i], defaults[i]);
                    wholePicture |= percent[i];
                }
                else if (sameKind)
                {
                    values[i] = basis!.Values[i];
                    percent[i] = basis.Percent[i];
                    wholePicture |= percent[i];
                }
                else
                {
                    values[i] = defaults[i];
                    wholePicture |= defaults[i] is > 0; // the defaults are fractions: 100 % or 50 %
                }
            }

            if (radial)
            {
                // Without a focus of its own, a radial gradient starts at its centre.
                values[3] = double.IsNaN(values[3]) ? values[0] : values[3];
                values[4] = double.IsNaN(values[4]) ? values[1] : values[4];
            }

            if (!boxUnits && wholePicture)
            {
                problems.Add("a gradient measured in per cent of the whole picture");
            }

            var stops = new List<SvgStop>();
            double alpha = 1;
            bool anyAlpha = false, mixed = false;
            double last = 0;
            foreach (var stop in e.Elements().Where(s => s.Name.LocalName == "stop"))
            {
                var sp = Props(stop);
                double offset = Math.Clamp(Number(sp, "offset", 0), 0, 1);
                offset = Math.Max(offset, last); // a stop never lies before the one written before it
                last = offset;
                var colour = sp.TryGetValue("stop-color", out var text) ? SvgColors.Parse(text) : (0, 0, 0, 1.0);
                if (colour is not { } c)
                {
                    problems.Add("a colour it cannot read (" + text + ")");
                    continue;
                }

                double a = Math.Clamp(Number(sp, "stop-opacity", 1) * c.Alpha, 0, 1);
                mixed |= anyAlpha && Math.Abs(a - alpha) > 0.004;
                alpha = anyAlpha ? alpha : a;
                anyAlpha = true;
                stops.Add(new SvgStop(offset, c.R, c.G, c.B));
            }

            if (mixed)
            {
                problems.Add("a gradient that fades to transparent");
            }

            if (stops.Count == 0)
            {
                if (basis is null)
                {
                    return null; // no stops at all: the shape gets no paint from it
                }

                stops = basis.Stops;
                alpha = basis.Alpha;
            }

            return new GradientDef(radial, boxUnits, values, percent, transform, stops, alpha);
        }

        // ── Clip and blur ────────────────────────────────────────────────────

        private SvgClip? ClipOf(string? value, Matrix2 matrix)
        {
            if (Reference(value) is not { } id)
            {
                return null;
            }

            if (!ids.TryGetValue(id, out var e) || e.Name.LocalName != "clipPath")
            {
                problems.Add("a clip path it cannot find (#" + id + ")");
                return null;
            }

            var own = Props(e);
            if (own.GetValueOrDefault("clipPathUnits") == "objectBoundingBox")
            {
                problems.Add("a clip path measured in fractions of the shape");
            }

            if (own.ContainsKey("clip-path"))
            {
                problems.Add("a clip path that is clipped itself");
            }

            var inside = matrix * TransformOf(own.GetValueOrDefault("transform"));
            var path = new List<PathSegment>();
            bool? evenOdd = null;
            foreach (var child in e.Elements())
            {
                string name = child.Name.LocalName;
                if (Ignored.Contains(name))
                {
                    continue;
                }

                if (!Shapes.Contains(name))
                {
                    problems.Add(name is "text" or "use" ? "a clip path made of text or re-used parts" : "a clip path made of <" + name + ">");
                    continue;
                }

                var props = Props(child);
                if (props.ContainsKey("clip-path"))
                {
                    problems.Add("a clip path that is clipped itself");
                }

                bool rule = (props.GetValueOrDefault("clip-rule") ?? own.GetValueOrDefault("clip-rule")) == "evenodd";
                if (evenOdd is { } before && before != rule)
                {
                    problems.Add("a clip path whose parts use different rules");
                }

                evenOdd = rule;
                if (PathOf(child) is { } part)
                {
                    var m = inside * TransformOf(props.GetValueOrDefault("transform"));
                    path.AddRange(part.Select(s => s.Transformed(m)));
                }
            }

            // An empty clip path hides everything; a move to nowhere says the same to whatever draws it.
            return new SvgClip(path.Count == 0 ? [PathSegment.Move(0, 0)] : path, evenOdd ?? false);
        }

        private double BlurOf(string? value, Matrix2 matrix)
        {
            if (Reference(value) is not { } id)
            {
                return 0;
            }

            if (!ids.TryGetValue(id, out var e) || e.Name.LocalName != "filter")
            {
                problems.Add("a filter it cannot find (#" + id + ")");
                return 0;
            }

            var steps = e.Elements().Where(s => !Ignored.Contains(s.Name.LocalName)).ToList();
            var filterProps = Props(e);
            if (steps.Count != 1 || steps[0].Name.LocalName != "feGaussianBlur" || filterProps.GetValueOrDefault("primitiveUnits") == "objectBoundingBox")
            {
                problems.Add("filters other than a plain blur");
                return 0;
            }

            var props = Props(steps[0]);
            if (props.TryGetValue("in", out var source) && source != "SourceGraphic")
            {
                problems.Add("filters other than a plain blur");
                return 0;
            }

            var deviation = Numbers(props.GetValueOrDefault("stdDeviation") ?? "0");
            if (deviation.Count == 0 || deviation.Count > 2 || deviation.Any(d => d < 0) || (deviation.Count == 2 && Math.Abs(deviation[0] - deviation[1]) > 1e-9))
            {
                problems.Add("a blur that differs between width and height");
                return 0;
            }

            return deviation[0] * matrix.Scale;
        }

        /// <summary>The id in "url(#id)"; null for none.</summary>
        private static string? Reference(string? value)
        {
            if (string.IsNullOrEmpty(value) || value == "none" || !value.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            int close = value.IndexOf(')', StringComparison.Ordinal);
            return close > 4 ? value[4..close].Trim().Trim('"', '\'').TrimStart('#') : null;
        }

        // ── Geometry ─────────────────────────────────────────────────────────

        private List<PathSegment>? PathOf(XElement e)
        {
            var props = Props(e);
            double N(string name) => Number(props, name, 0);
            switch (e.Name.LocalName)
            {
                case "path":
                {
                    string? d = e.Attribute("d")?.Value;
                    if (string.IsNullOrWhiteSpace(d))
                    {
                        return null;
                    }

                    var path = SvgPathData.Parse(d);
                    if (path is null)
                    {
                        problems.Add("path data it cannot read");
                    }

                    return path;
                }

                case "rect":
                {
                    double x = N("x"), y = N("y"), w = N("width"), h = N("height");
                    if (w <= 0 || h <= 0)
                    {
                        return null;
                    }

                    double rx = props.ContainsKey("rx") ? N("rx") : -1, ry = props.ContainsKey("ry") ? N("ry") : -1;
                    rx = rx < 0 ? Math.Max(ry, 0) : rx;
                    ry = ry < 0 ? rx : ry;
                    rx = Math.Min(rx, w / 2);
                    ry = Math.Min(ry, h / 2);
                    string F(double v) => SvgDrawing.F(v);
                    return SvgPathData.Parse(rx <= 0 || ry <= 0
                        ? $"M {F(x)} {F(y)} H {F(x + w)} V {F(y + h)} H {F(x)} Z"
                        : $"M {F(x + rx)} {F(y)} H {F(x + w - rx)} A {F(rx)} {F(ry)} 0 0 1 {F(x + w)} {F(y + ry)} V {F(y + h - ry)} "
                          + $"A {F(rx)} {F(ry)} 0 0 1 {F(x + w - rx)} {F(y + h)} H {F(x + rx)} A {F(rx)} {F(ry)} 0 0 1 {F(x)} {F(y + h - ry)} "
                          + $"V {F(y + ry)} A {F(rx)} {F(ry)} 0 0 1 {F(x + rx)} {F(y)} Z");
                }

                case "circle":
                case "ellipse":
                {
                    double cx = N("cx"), cy = N("cy");
                    double rx = e.Name.LocalName == "circle" ? N("r") : N("rx"), ry = e.Name.LocalName == "circle" ? N("r") : N("ry");
                    if (rx <= 0 || ry <= 0)
                    {
                        return null;
                    }

                    string F(double v) => SvgDrawing.F(v);
                    return SvgPathData.Parse($"M {F(cx + rx)} {F(cy)} A {F(rx)} {F(ry)} 0 1 1 {F(cx - rx)} {F(cy)} A {F(rx)} {F(ry)} 0 1 1 {F(cx + rx)} {F(cy)} Z");
                }

                case "line":
                    return [PathSegment.Move(N("x1"), N("y1")), PathSegment.Line(N("x2"), N("y2"))];
                default:
                {
                    var p = Numbers(e.Attribute("points")?.Value ?? string.Empty);
                    if (p.Count < 4)
                    {
                        return null;
                    }

                    var path = new List<PathSegment> { PathSegment.Move(p[0], p[1]) };
                    for (int i = 2; i + 1 < p.Count; i += 2)
                    {
                        path.Add(PathSegment.Line(p[i], p[i + 1]));
                    }

                    if (e.Name.LocalName == "polygon")
                    {
                        path.Add(PathSegment.Close);
                    }

                    return path;
                }
            }
        }

        private Matrix2 TransformOf(string? text)
        {
            var result = Matrix2.Identity;
            if (string.IsNullOrWhiteSpace(text))
            {
                return result;
            }

            if (TransformPart.Replace(text, string.Empty).Trim().Trim(',').Trim().Length > 0)
            {
                problems.Add("a transform it cannot read");
                return result;
            }

            foreach (Match m in TransformPart.Matches(text))
            {
                var n = Numbers(m.Groups[2].Value);
                Matrix2? t = m.Groups[1].Value switch
                {
                    "matrix" when n.Count == 6 => new Matrix2(n[0], n[1], n[2], n[3], n[4], n[5]),
                    "translate" when n.Count is 1 or 2 => new Matrix2(1, 0, 0, 1, n[0], n.Count > 1 ? n[1] : 0),
                    "scale" when n.Count is 1 or 2 => new Matrix2(n[0], 0, 0, n.Count > 1 ? n[1] : n[0], 0, 0),
                    "rotate" when n.Count is 1 or 3 => Rotate(n[0], n.Count == 3 ? n[1] : 0, n.Count == 3 ? n[2] : 0),
                    "skewX" when n.Count == 1 => new Matrix2(1, 0, Math.Tan(n[0] * Math.PI / 180), 1, 0, 0),
                    "skewY" when n.Count == 1 => new Matrix2(1, Math.Tan(n[0] * Math.PI / 180), 0, 1, 0, 0),
                    _ => null,
                };
                if (t is null)
                {
                    problems.Add("a transform it cannot read");
                    return Matrix2.Identity;
                }

                result *= t.Value;
            }

            return result;
        }

        private static Matrix2 Rotate(double degrees, double cx, double cy)
        {
            double r = degrees * Math.PI / 180, cos = Math.Cos(r), sin = Math.Sin(r);
            return new Matrix2(1, 0, 0, 1, cx, cy) * new Matrix2(cos, sin, -sin, cos, 0, 0) * new Matrix2(1, 0, 0, 1, -cx, -cy);
        }
    }

    private static readonly Regex TransformPart = new(@"(matrix|translate|scale|rotate|skewX|skewY)\s*\(([^)]*)\)", RegexOptions.CultureInvariant);

    private static readonly Regex NumberToken = new(@"[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?", RegexOptions.CultureInvariant);

    private static List<double> Numbers(string text) =>
        NumberToken.Matches(text).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();

    private static (double X, double Y, double W, double H)? ViewBox(XElement svg, SortedSet<string> problems)
    {
        var numbers = Numbers(svg.Attribute("viewBox")?.Value ?? string.Empty);
        if (numbers.Count == 4 && numbers[2] > 0 && numbers[3] > 0)
        {
            return (numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        double? Length(string name)
        {
            string? s = svg.Attribute(name)?.Value.Trim();
            if (s is null)
            {
                return null;
            }

            if (s.EndsWith("px", StringComparison.Ordinal))
            {
                s = s[..^2];
            }

            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n > 0)
            {
                return n;
            }

            problems.Add("a size without a viewBox in a unit other than pixels");
            return null;
        }

        return Length("width") is { } w && Length("height") is { } h ? (0, 0, w, h) : null;
    }
}

/// <summary>SVG colours: #RGB, #RRGGBB (with or without transparency), rgb(), rgba() and the common names.</summary>
internal static class SvgColors
{
    private static readonly Regex Function = new(@"^rgba?\(\s*([\d.]+%?)\s*[, ]\s*([\d.]+%?)\s*[, ]\s*([\d.]+%?)\s*(?:[,/]\s*([\d.]+%?)\s*)?\)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, int> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0x000000, ["white"] = 0xFFFFFF, ["red"] = 0xFF0000, ["green"] = 0x008000, ["blue"] = 0x0000FF, ["yellow"] = 0xFFFF00,
        ["gray"] = 0x808080, ["grey"] = 0x808080, ["silver"] = 0xC0C0C0, ["maroon"] = 0x800000, ["purple"] = 0x800080, ["fuchsia"] = 0xFF00FF,
        ["magenta"] = 0xFF00FF, ["lime"] = 0x00FF00, ["olive"] = 0x808000, ["navy"] = 0x000080, ["teal"] = 0x008080, ["aqua"] = 0x00FFFF,
        ["cyan"] = 0x00FFFF, ["orange"] = 0xFFA500, ["pink"] = 0xFFC0CB, ["brown"] = 0xA52A2A, ["gold"] = 0xFFD700, ["darkgray"] = 0xA9A9A9,
        ["darkgrey"] = 0xA9A9A9, ["lightgray"] = 0xD3D3D3, ["lightgrey"] = 0xD3D3D3, ["dimgray"] = 0x696969, ["dimgrey"] = 0x696969,
        ["darkred"] = 0x8B0000, ["darkgreen"] = 0x006400, ["darkblue"] = 0x00008B, ["whitesmoke"] = 0xF5F5F5,
    };

    public static (byte R, byte G, byte B, double Alpha)? Parse(string value)
    {
        string v = value.Trim();
        if (v.StartsWith('#'))
        {
            string hex = v[1..];
            if (!hex.All(Uri.IsHexDigit) || hex.Length is not (3 or 4 or 6 or 8))
            {
                return null;
            }

            if (hex.Length <= 4)
            {
                hex = string.Concat(hex.Select(c => new string(c, 2)));
            }

            int n = int.Parse(hex[..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            double alpha = hex.Length == 8 ? int.Parse(hex[6..], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0 : 1;
            return ((byte)(n >> 16), (byte)(n >> 8), (byte)n, alpha);
        }

        var m = Function.Match(v);
        if (m.Success)
        {
            static bool Part(string s, double full, out double result)
            {
                bool percent = s.EndsWith('%');
                bool ok = double.TryParse(percent ? s[..^1] : s, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
                result = percent ? result / 100 * full : result;
                return ok;
            }

            if (!Part(m.Groups[1].Value, 255, out var r) || !Part(m.Groups[2].Value, 255, out var g) || !Part(m.Groups[3].Value, 255, out var b))
            {
                return null;
            }

            double alpha = 1;
            if (m.Groups[4].Success && !Part(m.Groups[4].Value, 1, out alpha))
            {
                return null;
            }

            static byte Channel(double c) => (byte)Math.Round(Math.Clamp(c, 0, 255));
            return (Channel(r), Channel(g), Channel(b), Math.Clamp(alpha, 0, 1));
        }

        return Names.TryGetValue(v, out int named) ? ((byte)(named >> 16), (byte)(named >> 8), (byte)named, 1) : null;
    }
}
