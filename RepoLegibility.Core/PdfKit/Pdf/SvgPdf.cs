using System.Text;
using AccessibleDocWriter.Core.Svg;

namespace AccessibleDocWriter.Core.Pdf;

/// <summary>
/// Writes an <see cref="SvgDrawing"/> into a PDF as what it is: outlines, filled and stroked, with
/// gradients as PDF shadings, clips as clips and a faded group as a transparency group. Only a
/// blurred part has no outline to keep; it alone becomes a picture with transparency, placed
/// where it belongs among the outlines. The drawing is one form (ISO 32000-1, 8.10) that fills the
/// unit square, so it is placed exactly as a picture is. PDF/A-2 allows all of it.
/// </summary>
internal sealed class SvgPdf(Func<int> reserve, Action<int, byte[]> set)
{
    /// <summary>How many pixels a blur's standard deviation spans in the picture made of a blurred part.</summary>
    private const double PixelsPerBlur = 6;

    private SvgDrawing drawing = null!;
    private int layerWidth;
    private int layerHeight;

    /// <summary>Writes the drawing's objects and returns the number of the form to place.</summary>
    public int Write(SvgDrawing svg)
    {
        drawing = svg;
        (layerWidth, layerHeight) = SvgPicture.CopySize(svg);
        var form = new Form();
        Nodes(svg.Root.Children, form);
        double w = svg.Width, h = svg.Height;

        // The form's own matrix takes the view box onto the unit square, top to top: SVG counts down, a PDF up.
        string head = "/Type /XObject /Subtype /Form /BBox " + Box() +
                      $" /Matrix [{N(1 / w)} 0 0 {N(-1 / h)} {N(-svg.MinX / w)} {N(1 + (svg.MinY / h))}] /Resources {form.Resources()}";
        int number = reserve();
        set(number, TaggedPdfWriter.StreamObject(head, PdfFormat.Bytes(form.Content.ToString())));
        return number;
    }

    private sealed class Form
    {
        public StringBuilder Content { get; } = new();

        private readonly List<string> states = [];
        private readonly List<int> patterns = [];
        private readonly List<int> objects = [];

        public string State(double fill, double stroke)
        {
            string body = $"<< /Type /ExtGState /ca {N(fill)} /CA {N(stroke)} >>";
            int at = states.IndexOf(body);
            if (at < 0)
            {
                states.Add(body);
                at = states.Count - 1;
            }

            return "/G" + PdfFormat.Int(at + 1);
        }

        public string Pattern(int number)
        {
            patterns.Add(number);
            return "/P" + PdfFormat.Int(patterns.Count);
        }

        public string XObject(int number)
        {
            objects.Add(number);
            return "/X" + PdfFormat.Int(objects.Count);
        }

        public string Resources()
        {
            var sb = new StringBuilder("<<");
            void List(string key, int count, Func<int, string> value)
            {
                if (count == 0)
                {
                    return;
                }

                sb.Append(" /").Append(key).Append(" <<");
                for (int i = 0; i < count; i++)
                {
                    sb.Append(" /").Append(key[0] == 'E' ? 'G' : key[0]).Append(PdfFormat.Int(i + 1)).Append(' ').Append(value(i));
                }

                sb.Append(" >>");
            }

            List("ExtGState", states.Count, i => states[i]);
            List("Pattern", patterns.Count, i => PdfFormat.Int(patterns[i]) + " 0 R");
            List("XObject", objects.Count, i => PdfFormat.Int(objects[i]) + " 0 R");
            return sb.Append(" >>").ToString();
        }
    }

    /// <summary>
    /// A number with eight decimals: a drawing's own units can be tiny or huge (a view box of 24 or
    /// of 20,000), and the four decimals that do for a page would bend it.
    /// </summary>
    private static string N(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "PDF numbers must be finite.");
        }

        double r = Math.Round(value, 8, MidpointRounding.AwayFromZero);
        return r == 0 ? "0" : r.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
    }

    private string Box() => $"[{N(drawing.MinX)} {N(drawing.MinY)} {N(drawing.MinX + drawing.Width)} {N(drawing.MinY + drawing.Height)}]";

    private void Nodes(IEnumerable<SvgNode> nodes, Form form)
    {
        foreach (var node in nodes)
        {
            if (node is SvgShape shape)
            {
                Shape(shape, form);
            }
            else
            {
                Group((SvgGroup)node, form);
            }
        }
    }

    private void Group(SvgGroup group, Form form)
    {
        var c = form.Content;
        c.Append("q\n");
        foreach (var clip in group.Clips)
        {
            Path(c, clip.Path);
            c.Append(clip.EvenOdd ? "W* n\n" : "W n\n");
        }

        if (group.Blur > 0)
        {
            // No outline survives a blur: this part is drawn into pixels, and placed here among the outlines.
            // What is blurred has no detail finer than the blur, so it needs far fewer pixels than a sharp picture:
            // enough that the blur still spans several of them.
            double spread = group.Blur * layerWidth / drawing.Width;
            double less = Math.Min(1, PixelsPerBlur / Math.Max(spread, 0.001));
            int w = Math.Max(1, (int)Math.Round(layerWidth * less)), h = Math.Max(1, (int)Math.Round(layerHeight * less));
            if (SvgRaster.Layer(drawing, group, w, h) is { } layer)
            {
                var pixels = layer.Image;
                string size = $"/Type /XObject /Subtype /Image /Width {PdfFormat.Int(pixels.Width)} /Height {PdfFormat.Int(pixels.Height)}";
                int mask = reserve(), image = reserve();
                set(mask, TaggedPdfWriter.StreamObject(size + " /ColorSpace /DeviceGray /BitsPerComponent 8", pixels.Alpha!));
                set(image, TaggedPdfWriter.StreamObject(size + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask " + PdfFormat.Int(mask) + " 0 R", pixels.Pixels!));
                if (group.Opacity < 1)
                {
                    c.Append(form.State(group.Opacity, group.Opacity)).Append(" gs\n");
                }

                // A picture fills the unit square bottom up; here "down" is the growing direction, so it is turned over.
                c.Append($"{N(layer.Width)} 0 0 {N(-layer.Height)} {N(layer.X)} {N(layer.Y + layer.Height)} cm\n").Append(form.XObject(image)).Append(" Do\n");
            }
        }
        else if (group.Opacity < 1)
        {
            // Faded as one picture: the shapes are drawn together first (a transparency group, 11.6.6), then faded.
            var inner = new Form();
            Nodes(group.Children, inner);
            int number = reserve();
            set(number, TaggedPdfWriter.StreamObject(
                "/Type /XObject /Subtype /Form /BBox " + Box() + " /Group << /S /Transparency /CS /DeviceRGB /I true >> /Resources " + inner.Resources(),
                PdfFormat.Bytes(inner.Content.ToString())));
            c.Append(form.State(group.Opacity, group.Opacity)).Append(" gs\n").Append(form.XObject(number)).Append(" Do\n");
        }
        else
        {
            Nodes(group.Children, form);
        }

        c.Append("Q\n");
    }

    private void Shape(SvgShape shape, Form form)
    {
        bool fill = shape.Fill is not null && shape.FillOpacity > 0;
        bool stroke = shape.Stroke is not null && shape.StrokeOpacity > 0 && shape.StrokeWidth > 0;
        if (!fill && !stroke)
        {
            return;
        }

        var c = form.Content;
        var m = shape.Transform;
        c.Append("q\n");
        double fillOpacity = fill ? shape.FillOpacity : 1, strokeOpacity = stroke ? shape.StrokeOpacity : 1;
        if (fillOpacity < 1 || strokeOpacity < 1)
        {
            c.Append(form.State(fillOpacity, strokeOpacity)).Append(" gs\n");
        }

        if (fill)
        {
            Colour(c, shape.Fill!, m, form, "rg", "cs", "scn");
        }

        if (stroke)
        {
            Colour(c, shape.Stroke!, m, form, "RG", "CS", "SCN");
            c.Append($"{N(shape.StrokeWidth)} w {PdfFormat.Int(shape.LineCap)} J {PdfFormat.Int(shape.LineJoin)} j {N(shape.MiterLimit)} M\n");
        }

        // The outline is drawn in the shape's own space, so a stroke is as wide and as slanted as the SVG has it.
        c.Append($"{N(m.A)} {N(m.B)} {N(m.C)} {N(m.D)} {N(m.E)} {N(m.F)} cm\n");
        Path(c, shape.Path);
        c.Append(fill && stroke ? (shape.EvenOdd ? "B*" : "B") : fill ? (shape.EvenOdd ? "f*" : "f") : "S").Append("\nQ\n");
    }

    private static void Path(StringBuilder c, IReadOnlyList<PathSegment> path)
    {
        foreach (var s in path)
        {
            switch (s.Kind)
            {
                case 'M':
                    c.Append($"{N(s.X)} {N(s.Y)} m\n");
                    break;
                case 'L':
                    c.Append($"{N(s.X)} {N(s.Y)} l\n");
                    break;
                case 'C':
                    c.Append($"{N(s.X1)} {N(s.Y1)} {N(s.X2)} {N(s.Y2)} {N(s.X)} {N(s.Y)} c\n");
                    break;
                default:
                    c.Append("h\n");
                    break;
            }
        }
    }

    private void Colour(StringBuilder c, SvgPaint paint, Matrix2 shapeMatrix, Form form, string rgb, string space, string set1)
    {
        if (paint is SvgColor colour)
        {
            c.Append($"{N(colour.R / 255.0)} {N(colour.G / 255.0)} {N(colour.B / 255.0)} {rgb}\n");
            return;
        }

        var gradient = (SvgGradient)paint;

        // A shading pattern has its own matrix, into the form's space: where the shape is, then where the gradient is in it.
        var m = shapeMatrix * gradient.Matrix;
        var (fx, fy) = SvgGradients.Focus(gradient);
        string coords = gradient.Radial
            ? $"/ShadingType 3 /Coords [{N(fx)} {N(fy)} 0 {N(gradient.X1)} {N(gradient.Y1)} {N(gradient.Radius)}]"
            : $"/ShadingType 2 /Coords [{N(gradient.X0)} {N(gradient.Y0)} {N(gradient.X1)} {N(gradient.Y1)}]";
        int number = reserve();
        set(number, PdfFormat.Bytes(
            $"<< /Type /Pattern /PatternType 2 /Matrix [{N(m.A)} {N(m.B)} {N(m.C)} {N(m.D)} {N(m.E)} {N(m.F)}] " +
            $"/Shading << {coords} /ColorSpace /DeviceRGB /Function {Function(gradient.Stops)} /Extend [true true] >> >>"));
        c.Append("/Pattern ").Append(space).Append(' ').Append(form.Pattern(number)).Append(' ').Append(set1).Append('\n');
    }

    /// <summary>The colours along a gradient as a PDF function of 0 to 1: one run between two stops, or several runs joined.</summary>
    internal static string Function(IReadOnlyList<SvgStop> stops)
    {
        var all = stops.ToList();
        if (all[0].Offset > 0)
        {
            all.Insert(0, all[0] with { Offset = 0 });
        }

        if (all[^1].Offset < 1)
        {
            all.Add(all[^1] with { Offset = 1 });
        }

        static string C(SvgStop s) => $"[{N(s.R / 255.0)} {N(s.G / 255.0)} {N(s.B / 255.0)}]";
        var runs = new List<(SvgStop From, SvgStop To)>();
        for (int i = 1; i < all.Count; i++)
        {
            if (all[i].Offset > all[i - 1].Offset)
            {
                runs.Add((all[i - 1], all[i])); // two stops at one place are a jump: the next run starts with the new colour
            }
        }

        static string Run((SvgStop From, SvgStop To) run) => $"<< /FunctionType 2 /Domain [0 1] /C0 {C(run.From)} /C1 {C(run.To)} /N 1 >>";
        if (runs.Count == 1)
        {
            return Run(runs[0]);
        }

        return "<< /FunctionType 3 /Domain [0 1] /Functions [" + string.Join(' ', runs.Select(Run)) + "] /Bounds [" +
               string.Join(' ', runs.Skip(1).Select(r => N(r.From.Offset))) + "] /Encode [" + string.Join(' ', runs.Select(_ => "0 1")) + "] >>";
    }
}
