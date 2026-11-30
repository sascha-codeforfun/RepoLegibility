using AccessibleDocWriter.Core.Images;

namespace AccessibleDocWriter.Core.Svg;

/// <summary>
/// Draws an <see cref="SvgDrawing"/> into pixels, without a library: outlines filled by their
/// winding or even-odd rule with smoothed edges, strokes with their joins and caps, gradients,
/// clips, groups faded as one, and the blur. It makes the PNG copy a .docx needs beside an SVG
/// and the picture the page shows, and for the PDF only the blurred parts, which have no outline
/// to keep. Colours are kept with their transparency multiplied in while drawing.
/// </summary>
public sealed class SvgRaster
{
    /// <summary>How many lines each pixel row is sampled on; more makes flat edges smoother.</summary>
    private const int Samples = 15;

    private readonly int width;
    private readonly int height;
    private readonly float[] coverage;
    private readonly List<Edge>[] rows;

    private SvgRaster(int width, int height)
    {
        this.width = width;
        this.height = height;
        coverage = new float[width * height];
        rows = new List<Edge>[height];
    }

    private readonly record struct Edge(double X0, double Y0, double X1, double Y1, int Direction);

    /// <summary>The whole drawing at a size in pixels, as red, green, blue and opacity bytes (not multiplied), row by row.</summary>
    public static byte[] Render(SvgDrawing drawing, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        var raster = new SvgRaster(width, height);
        var target = new float[width * height * 4];
        raster.Draw(drawing.Root, Device(drawing, width, height), target);
        var bytes = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            float a = Math.Clamp(target[(i * 4) + 3], 0, 1);
            if (a <= 0)
            {
                continue;
            }

            for (int c = 0; c < 3; c++)
            {
                bytes[(i * 4) + c] = (byte)Math.Clamp((int)MathF.Round(target[(i * 4) + c] / a * 255), 0, 255);
            }

            bytes[(i * 4) + 3] = (byte)MathF.Round(a * 255);
        }

        return bytes;
    }

    /// <summary>
    /// One blurred group as a picture with transparency, with the box it covers in the drawing's
    /// units; the group's own clip and fading are left to whoever places it. Null when nothing shows.
    /// <paramref name="width"/> and <paramref name="height"/> are the pixels the whole drawing would have.
    /// </summary>
    internal static (PixelImage Image, double X, double Y, double Width, double Height)? Layer(SvgDrawing drawing, SvgGroup group, int width, int height)
    {
        var raster = new SvgRaster(width, height);
        var device = Device(drawing, width, height);
        var layer = new float[width * height * 4];
        foreach (var child in group.Children)
        {
            raster.Draw(child, device, layer);
        }

        Blur(layer, width, height, group.Blur * device.Scale);
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (layer[(((y * width) + x) * 4) + 3] > 0.002f)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        if (maxX < 0)
        {
            return null;
        }

        int w = maxX - minX + 1, h = maxY - minY + 1;
        var pixels = new byte[w * h * 3];
        var alpha = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int from = (((y + minY) * width) + x + minX) * 4, to = (y * w) + x;
                float a = Math.Clamp(layer[from + 3], 0, 1);
                alpha[to] = (byte)MathF.Round(a * 255);
                for (int c = 0; c < 3; c++)
                {
                    pixels[(to * 3) + c] = a <= 0 ? (byte)0 : (byte)Math.Clamp((int)MathF.Round(layer[from + c] / a * 255), 0, 255);
                }
            }
        }

        double sx = drawing.Width / width, sy = drawing.Height / height;
        return (new PixelImage { Width = w, Height = h, Channels = 3, Pixels = pixels, Alpha = alpha },
            drawing.MinX + (minX * sx), drawing.MinY + (minY * sy), w * sx, h * sy);
    }

    private static Matrix2 Device(SvgDrawing drawing, int width, int height)
    {
        double sx = width / drawing.Width, sy = height / drawing.Height;
        return new Matrix2(sx, 0, 0, sy, -drawing.MinX * sx, -drawing.MinY * sy);
    }

    // ── Tree ─────────────────────────────────────────────────────────────────

    private void Draw(SvgNode node, Matrix2 device, float[] target)
    {
        if (node is SvgShape shape)
        {
            Draw(shape, device, target);
            return;
        }

        var group = (SvgGroup)node;
        bool plain = group.Opacity >= 1 && group.Blur <= 0 && group.Clips.Count == 0;
        var layer = plain ? target : new float[target.Length];
        foreach (var child in group.Children)
        {
            Draw(child, device, layer);
        }

        if (plain)
        {
            return;
        }

        // SVG's order: blur first, then the clip, then the fading.
        Blur(layer, width, height, group.Blur * device.Scale);
        foreach (var clip in group.Clips)
        {
            var box = Cover(Polygons(clip.Path, device), clip.EvenOdd);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width) + x;
                    float c = box is { } b && y >= b.MinY && y <= b.MaxY && x >= b.MinX && x <= b.MaxX ? Math.Min(1, coverage[i]) : 0;
                    if (c < 1)
                    {
                        layer[i * 4] *= c;
                        layer[(i * 4) + 1] *= c;
                        layer[(i * 4) + 2] *= c;
                        layer[(i * 4) + 3] *= c;
                    }
                }
            }

            Clear(box);
        }

        float fade = (float)group.Opacity;
        for (int i = 0; i < layer.Length; i += 4)
        {
            float a = layer[i + 3] * fade;
            if (a <= 0)
            {
                continue;
            }

            float keep = 1 - a;
            target[i] = (layer[i] * fade) + (target[i] * keep);
            target[i + 1] = (layer[i + 1] * fade) + (target[i + 1] * keep);
            target[i + 2] = (layer[i + 2] * fade) + (target[i + 2] * keep);
            target[i + 3] = a + (target[i + 3] * keep);
        }
    }

    private void Draw(SvgShape shape, Matrix2 device, float[] target)
    {
        var matrix = device * shape.Transform;
        double scale = matrix.Scale;
        if (scale <= 0)
        {
            return;
        }

        if (shape.Fill is not null && shape.FillOpacity > 0)
        {
            Paint(Cover(Polygons(shape.Path, matrix), shape.EvenOdd), shape.Fill, matrix, shape.FillOpacity, target);
        }

        if (shape.Stroke is not null && shape.StrokeOpacity > 0 && shape.StrokeWidth > 0)
        {
            var outline = Outline(shape, 0.2 / scale);
            var polygons = new List<List<(double X, double Y)>>(outline.Count);
            foreach (var piece in outline)
            {
                var moved = new List<(double X, double Y)>(piece.Count);
                double area = 0;
                for (int i = 0; i < piece.Count; i++)
                {
                    moved.Add(matrix.Apply(piece[i].X, piece[i].Y));
                }

                for (int i = 0; i < moved.Count; i++)
                {
                    var a = moved[i];
                    var b = moved[(i + 1) % moved.Count];
                    area += (a.X * b.Y) - (b.X * a.Y);
                }

                if (area < 0)
                {
                    moved.Reverse(); // all pieces turn the same way, so where they overlap they add up to one stroke
                }

                polygons.Add(moved);
            }

            Paint(Cover(polygons, false), shape.Stroke, matrix, shape.StrokeOpacity, target);
        }
    }

    private static List<List<(double X, double Y)>> Polygons(IReadOnlyList<PathSegment> path, Matrix2 matrix) =>
        SvgPathData.Flatten(path, matrix, 0.2).Select(run => run.Points).ToList();

    // ── Strokes ──────────────────────────────────────────────────────────────

    /// <summary>A stroke as pieces that together cover it: a box along every line, and what the joins and caps add.</summary>
    private static List<List<(double X, double Y)>> Outline(SvgShape shape, double tolerance)
    {
        var pieces = new List<List<(double X, double Y)>>();
        double half = shape.StrokeWidth / 2;
        int round = Math.Clamp((int)Math.Ceiling(Math.PI / Math.Acos(Math.Max(-1, 1 - (tolerance / Math.Max(half, tolerance))))), 8, 72);

        void Circle((double X, double Y) at)
        {
            var circle = new List<(double X, double Y)>(round);
            for (int i = 0; i < round; i++)
            {
                double angle = 2 * Math.PI * i / round;
                circle.Add((at.X + (half * Math.Cos(angle)), at.Y + (half * Math.Sin(angle))));
            }

            pieces.Add(circle);
        }

        foreach (var (raw, closedRun) in SvgPathData.Flatten(shape.Path, Matrix2.Identity, tolerance))
        {
            var points = new List<(double X, double Y)>(raw.Count);
            foreach (var p in raw)
            {
                if (points.Count == 0 || Math.Abs(points[^1].X - p.X) > 1e-9 || Math.Abs(points[^1].Y - p.Y) > 1e-9)
                {
                    points.Add(p);
                }
            }

            bool closed = closedRun;
            if (closed && points.Count > 1 && Math.Abs(points[^1].X - points[0].X) < 1e-9 && Math.Abs(points[^1].Y - points[0].Y) < 1e-9)
            {
                points.RemoveAt(points.Count - 1);
            }

            if (points.Count == 1)
            {
                // A line of no length shows only by its caps.
                var p = points[0];
                if (shape.LineCap == 1)
                {
                    Circle(p);
                }
                else if (shape.LineCap == 2)
                {
                    pieces.Add([(p.X - half, p.Y - half), (p.X + half, p.Y - half), (p.X + half, p.Y + half), (p.X - half, p.Y + half)]);
                }

                continue;
            }

            closed &= points.Count > 2;
            int count = closed ? points.Count : points.Count - 1;
            var directions = new (double X, double Y)[count];
            for (int i = 0; i < count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                double length = Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));
                directions[i] = ((b.X - a.X) / length, (b.Y - a.Y) / length);
            }

            for (int i = 0; i < count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                var d = directions[i];
                if (!closed && shape.LineCap == 2)
                {
                    a = i == 0 ? (a.X - (d.X * half), a.Y - (d.Y * half)) : a;
                    b = i == count - 1 ? (b.X + (d.X * half), b.Y + (d.Y * half)) : b;
                }

                double nx = -d.Y * half, ny = d.X * half;
                pieces.Add([(a.X + nx, a.Y + ny), (b.X + nx, b.Y + ny), (b.X - nx, b.Y - ny), (a.X - nx, a.Y - ny)]);
            }

            for (int i = closed ? 0 : 1; i < count; i++)
            {
                var at = points[i];
                var d1 = directions[(i - 1 + count) % count];
                var d2 = directions[i];
                double cross = (d1.X * d2.Y) - (d1.Y * d2.X), dot = (d1.X * d2.X) + (d1.Y * d2.Y);
                if (Math.Abs(cross) < 1e-9 && dot > 0)
                {
                    continue; // straight on: nothing to fill
                }

                // The side the line turns away from is the one with the gap.
                double side = cross > 0 ? -1 : 1;
                (double X, double Y) o1 = (-d1.Y * half * side, d1.X * half * side), o2 = (-d2.Y * half * side, d2.X * half * side);
                pieces.Add([at, (at.X + o1.X, at.Y + o1.Y), (at.X + o2.X, at.Y + o2.Y)]);
                if (shape.LineJoin == 1)
                {
                    if (dot < 0.99)
                    {
                        Circle(at);
                    }
                }
                else if (shape.LineJoin == 0 && dot > -0.9999)
                {
                    double cosHalf = Math.Sqrt((1 + dot) / 2);
                    if (1 / cosHalf <= shape.MiterLimit)
                    {
                        double mx = o1.X + o2.X, my = o1.Y + o2.Y, length = Math.Sqrt((mx * mx) + (my * my));
                        if (length > 1e-12)
                        {
                            double reach = half / cosHalf;
                            pieces.Add([at, (at.X + o1.X, at.Y + o1.Y), (at.X + (mx / length * reach), at.Y + (my / length * reach)), (at.X + o2.X, at.Y + o2.Y)]);
                        }
                    }
                }
            }

            if (!closed && shape.LineCap == 1)
            {
                Circle(points[0]);
                Circle(points[^1]);
            }
        }

        return pieces;
    }

    // ── Coverage ─────────────────────────────────────────────────────────────

    private readonly record struct Box(int MinX, int MinY, int MaxX, int MaxY);

    /// <summary>
    /// Works out how much of every pixel the polygons cover (0 to 1, in <see cref="coverage"/>) and
    /// returns the box of pixels touched; null when none is. <see cref="Clear"/> empties it again.
    /// </summary>
    private Box? Cover(List<List<(double X, double Y)>> polygons, bool evenOdd)
    {
        int top = height, bottom = -1;
        double left = double.MaxValue, right = double.MinValue;
        var touched = new List<int>();
        foreach (var polygon in polygons)
        {
            if (polygon.Count < 2)
            {
                continue;
            }

            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                if (a.Y == b.Y || !double.IsFinite(a.X + a.Y + b.X + b.Y))
                {
                    continue;
                }

                var edge = a.Y < b.Y ? new Edge(a.X, a.Y, b.X, b.Y, 1) : new Edge(b.X, b.Y, a.X, a.Y, -1);
                int first = Math.Max(0, (int)Math.Floor(edge.Y0)), last = Math.Min(height - 1, (int)Math.Floor(edge.Y1));
                for (int y = first; y <= last; y++)
                {
                    if (rows[y] is null)
                    {
                        rows[y] = [];
                    }

                    if (rows[y].Count == 0)
                    {
                        touched.Add(y);
                    }

                    rows[y].Add(edge);
                }

                left = Math.Min(left, Math.Min(a.X, b.X));
                right = Math.Max(right, Math.Max(a.X, b.X));
            }
        }

        if (touched.Count == 0)
        {
            return null;
        }

        var crossings = new List<(double X, int Direction)>();
        float weight = 1f / Samples;
        foreach (int y in touched)
        {
            var edges = rows[y];
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
            for (int s = 0; s < Samples; s++)
            {
                double line = y + ((s + 0.5) / Samples);
                crossings.Clear();
                foreach (var e in edges)
                {
                    if (line >= e.Y0 && line < e.Y1)
                    {
                        crossings.Add((e.X0 + ((line - e.Y0) * (e.X1 - e.X0) / (e.Y1 - e.Y0)), e.Direction));
                    }
                }

                if (crossings.Count < 2)
                {
                    continue;
                }

                crossings.Sort(static (a, b) => a.X.CompareTo(b.X));
                int winding = 0;
                for (int i = 0; i < crossings.Count - 1; i++)
                {
                    winding += crossings[i].Direction;
                    bool inside = evenOdd ? (winding & 1) != 0 : winding != 0;
                    if (inside)
                    {
                        Span(y, crossings[i].X, crossings[i + 1].X, weight);
                    }
                }
            }

            edges.Clear();
        }

        int minX = Math.Clamp((int)Math.Floor(left), 0, width - 1), maxX = Math.Clamp((int)Math.Ceiling(right), 0, width - 1);
        return new Box(minX, top, maxX, bottom);
    }

    private void Span(int y, double from, double to, float weight)
    {
        from = Math.Max(from, 0);
        to = Math.Min(to, width);
        if (to <= from)
        {
            return;
        }

        int first = (int)from, last = Math.Min((int)to, width - 1), row = y * width;
        if (first == last)
        {
            coverage[row + first] += (float)(to - from) * weight;
            return;
        }

        coverage[row + first] += (float)(first + 1 - from) * weight;
        for (int x = first + 1; x < last; x++)
        {
            coverage[row + x] += weight;
        }

        coverage[row + last] += (float)(to - last) * weight;
    }

    private void Clear(Box? box)
    {
        if (box is { } b)
        {
            for (int y = b.MinY; y <= b.MaxY; y++)
            {
                Array.Clear(coverage, (y * width) + b.MinX, b.MaxX - b.MinX + 1);
            }
        }
    }

    // ── Paint ────────────────────────────────────────────────────────────────

    private void Paint(Box? covered, SvgPaint paint, Matrix2 matrix, double opacity, float[] target)
    {
        if (covered is not { } box)
        {
            return;
        }

        var colour = paint as SvgColor;
        var shade = paint is SvgGradient gradient ? new Shade(gradient, matrix) : null;
        Span<float> rgb = stackalloc float[3];
        if (colour is not null)
        {
            rgb[0] = colour.R / 255f;
            rgb[1] = colour.G / 255f;
            rgb[2] = colour.B / 255f;
        }

        for (int y = box.MinY; y <= box.MaxY; y++)
        {
            for (int x = box.MinX; x <= box.MaxX; x++)
            {
                int i = (y * width) + x;
                float c = coverage[i];
                if (c <= 0)
                {
                    continue;
                }

                coverage[i] = 0;
                float a = Math.Min(1, c) * (float)opacity;
                shade?.At(x + 0.5, y + 0.5, rgb);
                float keep = 1 - a;
                int t = i * 4;
                target[t] = (rgb[0] * a) + (target[t] * keep);
                target[t + 1] = (rgb[1] * a) + (target[t + 1] * keep);
                target[t + 2] = (rgb[2] * a) + (target[t + 2] * keep);
                target[t + 3] = a + (target[t + 3] * keep);
            }
        }
    }

    /// <summary>A gradient asked for its colour at a pixel.</summary>
    private sealed class Shade
    {
        private readonly SvgGradient gradient;
        private readonly Matrix2? back;
        private readonly double fx;
        private readonly double fy;

        public Shade(SvgGradient gradient, Matrix2 shapeToDevice)
        {
            this.gradient = gradient;
            back = (shapeToDevice * gradient.Matrix).Inverse();
            (fx, fy) = SvgGradients.Focus(gradient);
        }

        public void At(double x, double y, Span<float> rgb)
        {
            double t = 1;
            if (back is { } m)
            {
                var (gx, gy) = m.Apply(x, y);
                if (gradient.Radial)
                {
                    // The circle through this point, among those growing from the focus to the outer circle.
                    double cdx = gradient.X1 - fx, cdy = gradient.Y1 - fy, pdx = gx - fx, pdy = gy - fy;
                    double a = (cdx * cdx) + (cdy * cdy) - (gradient.Radius * gradient.Radius), b = (pdx * cdx) + (pdy * cdy), c = (pdx * pdx) + (pdy * pdy);
                    double disc = (b * b) - (a * c);
                    t = gradient.Radius <= 0 || a >= 0 || disc < 0 ? 1 : (b - Math.Sqrt(disc)) / a;
                }
                else
                {
                    double dx = gradient.X1 - gradient.X0, dy = gradient.Y1 - gradient.Y0, length = (dx * dx) + (dy * dy);
                    t = length <= 0 ? 1 : (((gx - gradient.X0) * dx) + ((gy - gradient.Y0) * dy)) / length;
                }
            }

            SvgGradients.ColourAt(gradient.Stops, t, rgb);
        }
    }

    // ── Blur ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// A Gaussian blur as three passes of a plain average each way, which is what SVG itself allows
    /// and takes the same time whatever the blur's size.
    /// </summary>
    private static void Blur(float[] layer, int width, int height, double sigma)
    {
        if (sigma < 0.05)
        {
            return;
        }

        // Three averages whose widths together spread as far as the blur asks (odd widths, so each is centred).
        double ideal = Math.Sqrt((12 * sigma * sigma / 3) + 1);
        int low = (int)Math.Floor(ideal);
        low -= low % 2 == 0 ? 1 : 0;
        low = Math.Max(1, low);
        int high = low + 2;
        int lows = (int)Math.Round(((12 * sigma * sigma) - (3 * low * low) - (12 * low) - 9) / ((-4 * low) - 4));
        var buffer = new float[layer.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            int radius = ((pass < lows ? low : high) - 1) / 2;
            if (radius == 0)
            {
                continue;
            }

            Average(layer, buffer, width, height, radius, horizontal: true);
            Average(buffer, layer, width, height, radius, horizontal: false);
        }
    }

    private static void Average(float[] from, float[] to, int width, int height, int radius, bool horizontal)
    {
        int lines = horizontal ? height : width, length = horizontal ? width : height, step = horizontal ? 4 : width * 4;
        float scale = 1f / ((2 * radius) + 1);
        Parallel.For(0, lines, line =>
        {
            int start = horizontal ? line * width * 4 : line * 4;
            for (int c = 0; c < 4; c++)
            {
                float sum = 0;
                for (int i = 0; i <= radius && i < length; i++)
                {
                    sum += from[start + (i * step) + c]; // beyond the picture there is nothing
                }

                for (int i = 0; i < length; i++)
                {
                    to[start + (i * step) + c] = sum * scale;
                    int add = i + radius + 1, drop = i - radius;
                    if (add < length)
                    {
                        sum += from[start + (add * step) + c];
                    }

                    if (drop >= 0)
                    {
                        sum -= from[start + (drop * step) + c];
                    }
                }
            }
        });
    }
}

/// <summary>What the pixel drawing and the PDF both need to know about a gradient, so they agree.</summary>
internal static class SvgGradients
{
    /// <summary>
    /// A radial gradient's focus. One outside the outer circle is moved just inside it, as SVG 1.1
    /// says (13.2.3): the colours would otherwise have no place to start from.
    /// </summary>
    public static (double X, double Y) Focus(SvgGradient gradient)
    {
        if (!gradient.Radial)
        {
            return (gradient.X0, gradient.Y0);
        }

        double dx = gradient.X0 - gradient.X1, dy = gradient.Y0 - gradient.Y1, distance = Math.Sqrt((dx * dx) + (dy * dy));
        double most = gradient.Radius * 0.99;
        return distance <= most || distance <= 0 ? (gradient.X0, gradient.Y0) : (gradient.X1 + (dx / distance * most), gradient.Y1 + (dy / distance * most));
    }

    public static void ColourAt(IReadOnlyList<SvgStop> stops, double t, Span<float> rgb)
    {
        var first = stops[0];
        var last = stops[^1];
        if (!(t > first.Offset))
        {
            Set(first, rgb);
            return;
        }

        if (t >= last.Offset)
        {
            Set(last, rgb);
            return;
        }

        for (int i = 1; i < stops.Count; i++)
        {
            var b = stops[i];
            if (t <= b.Offset)
            {
                var a = stops[i - 1];
                float f = b.Offset - a.Offset <= 0 ? 1 : (float)((t - a.Offset) / (b.Offset - a.Offset));
                rgb[0] = (a.R + ((b.R - a.R) * f)) / 255f;
                rgb[1] = (a.G + ((b.G - a.G) * f)) / 255f;
                rgb[2] = (a.B + ((b.B - a.B) * f)) / 255f;
                return;
            }
        }

        Set(last, rgb);
    }

    private static void Set(SvgStop stop, Span<float> rgb)
    {
        rgb[0] = stop.R / 255f;
        rgb[1] = stop.G / 255f;
        rgb[2] = stop.B / 255f;
    }
}
