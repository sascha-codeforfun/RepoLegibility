using System.Globalization;

namespace AccessibleDocWriter.Core.Svg;

/// <summary>
/// SVG path data read into moves, lines, curves and closes with absolute coordinates: relative
/// commands, horizontal and vertical lines, smooth and quadratic curves and arcs are all turned
/// into those four, so whatever draws the outline needs to know nothing else.
/// </summary>
public static class SvgPathData
{
    /// <summary>The outline of path data, or null when the data does not read.</summary>
    public static List<PathSegment>? Parse(string data)
    {
        var result = new List<PathSegment>();
        int i = 0;
        char command = '\0';
        double cx = 0, cy = 0, sx = 0, sy = 0, lastX = 0, lastY = 0; // current point, subpath start, last control point
        char lastKind = '\0';
        bool first = true;
        var v = new double[7];
        while (true)
        {
            Skip(data, ref i);
            if (i >= data.Length)
            {
                break;
            }

            char c = data[i];
            if (char.IsAsciiLetter(c))
            {
                if ("MLHVCSQTAZ".IndexOf(char.ToUpperInvariant(c)) < 0)
                {
                    return null;
                }

                command = c;
                i++;
                first = true;
                if (char.ToUpperInvariant(c) == 'Z')
                {
                    result.Add(PathSegment.Close);
                    cx = sx;
                    cy = sy;
                    lastKind = 'Z';
                    continue;
                }
            }
            else if (command == '\0' || char.ToUpperInvariant(command) == 'Z')
            {
                return null;
            }
            else if (!first && char.ToUpperInvariant(command) == 'M')
            {
                command = command == 'M' ? 'L' : 'l'; // further pairs after a move are lines
            }

            if (result.Count == 0 && char.ToUpperInvariant(command) != 'M')
            {
                return null; // an outline begins with a move
            }

            char upper = char.ToUpperInvariant(command);
            bool relative = command != upper;
            int count = upper switch { 'H' or 'V' => 1, 'M' or 'L' or 'T' => 2, 'S' or 'Q' => 4, 'C' => 6, _ => 7 };
            for (int k = 0; k < count; k++)
            {
                Skip(data, ref i);
                if (upper == 'A' && (k == 3 || k == 4))
                {
                    if (i >= data.Length || (data[i] != '0' && data[i] != '1'))
                    {
                        return null;
                    }

                    v[k] = data[i] - '0'; // an arc's two flags are single digits and may stand packed together
                    i++;
                    continue;
                }

                if (!Number(data, ref i, out v[k]))
                {
                    return null;
                }
            }

            double ox = relative ? cx : 0, oy = relative ? cy : 0;
            switch (upper)
            {
                case 'M':
                    cx = v[0] + ox;
                    cy = v[1] + oy;
                    sx = cx;
                    sy = cy;
                    result.Add(PathSegment.Move(cx, cy));
                    break;
                case 'L':
                    cx = v[0] + ox;
                    cy = v[1] + oy;
                    result.Add(PathSegment.Line(cx, cy));
                    break;
                case 'H':
                    cx = v[0] + ox;
                    result.Add(PathSegment.Line(cx, cy));
                    break;
                case 'V':
                    cy = v[0] + oy;
                    result.Add(PathSegment.Line(cx, cy));
                    break;
                case 'C':
                    result.Add(PathSegment.Curve(v[0] + ox, v[1] + oy, v[2] + ox, v[3] + oy, v[4] + ox, v[5] + oy));
                    lastX = v[2] + ox;
                    lastY = v[3] + oy;
                    cx = v[4] + ox;
                    cy = v[5] + oy;
                    break;
                case 'S':
                {
                    // The first control point mirrors the one before, when the one before was a curve.
                    double x1 = lastKind == 'C' ? (2 * cx) - lastX : cx, y1 = lastKind == 'C' ? (2 * cy) - lastY : cy;
                    result.Add(PathSegment.Curve(x1, y1, v[0] + ox, v[1] + oy, v[2] + ox, v[3] + oy));
                    lastX = v[0] + ox;
                    lastY = v[1] + oy;
                    cx = v[2] + ox;
                    cy = v[3] + oy;
                    break;
                }

                case 'Q':
                case 'T':
                {
                    double qx, qy, ex, ey;
                    if (upper == 'Q')
                    {
                        qx = v[0] + ox;
                        qy = v[1] + oy;
                        ex = v[2] + ox;
                        ey = v[3] + oy;
                    }
                    else
                    {
                        qx = lastKind == 'Q' ? (2 * cx) - lastX : cx;
                        qy = lastKind == 'Q' ? (2 * cy) - lastY : cy;
                        ex = v[0] + ox;
                        ey = v[1] + oy;
                    }

                    // A quadratic curve as the cubic that draws the same line.
                    result.Add(PathSegment.Curve(cx + (2.0 / 3 * (qx - cx)), cy + (2.0 / 3 * (qy - cy)), ex + (2.0 / 3 * (qx - ex)), ey + (2.0 / 3 * (qy - ey)), ex, ey));
                    lastX = qx;
                    lastY = qy;
                    cx = ex;
                    cy = ey;
                    break;
                }

                case 'A':
                    Arc(result, cx, cy, v[0], v[1], v[2], v[3] != 0, v[4] != 0, v[5] + ox, v[6] + oy);
                    cx = v[5] + ox;
                    cy = v[6] + oy;
                    break;
            }

            lastKind = upper switch { 'C' or 'S' => 'C', 'Q' or 'T' => 'Q', _ => upper };
            first = false;
        }

        return result.Count == 0 ? null : result;
    }

    private static void Skip(string d, ref int i)
    {
        while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ','))
        {
            i++;
        }
    }

    /// <summary>Reads one number where SVG allows them packed: "1.15.15" is 1.15 and .15, "1-2" is 1 and -2.</summary>
    private static bool Number(string d, ref int i, out double value)
    {
        int start = i;
        if (i < d.Length && (d[i] == '+' || d[i] == '-'))
        {
            i++;
        }

        int digits = 0;
        while (i < d.Length && char.IsAsciiDigit(d[i]))
        {
            i++;
            digits++;
        }

        if (i < d.Length && d[i] == '.')
        {
            i++;
            while (i < d.Length && char.IsAsciiDigit(d[i]))
            {
                i++;
                digits++;
            }
        }

        if (digits > 0 && i < d.Length && (d[i] == 'e' || d[i] == 'E'))
        {
            int mark = i++;
            if (i < d.Length && (d[i] == '+' || d[i] == '-'))
            {
                i++;
            }

            int exponent = 0;
            while (i < d.Length && char.IsAsciiDigit(d[i]))
            {
                i++;
                exponent++;
            }

            if (exponent == 0)
            {
                i = mark;
            }
        }

        value = 0;
        return digits > 0 && double.TryParse(d.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>An elliptical arc as curves, a quarter turn at most each (SVG implementation notes, F.6).</summary>
    private static void Arc(List<PathSegment> result, double x0, double y0, double rx, double ry, double degrees, bool large, bool sweep, double x, double y)
    {
        rx = Math.Abs(rx);
        ry = Math.Abs(ry);
        if ((x0 == x && y0 == y) || rx == 0 || ry == 0)
        {
            if (x0 != x || y0 != y)
            {
                result.Add(PathSegment.Line(x, y));
            }

            return;
        }

        double phi = degrees * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (x0 - x) / 2, dy = (y0 - y) / 2;
        double px = (cos * dx) + (sin * dy), py = (-sin * dx) + (cos * dy);
        double lambda = ((px * px) / (rx * rx)) + ((py * py) / (ry * ry));
        if (lambda > 1)
        {
            double grow = Math.Sqrt(lambda); // radii too small to reach: made just large enough
            rx *= grow;
            ry *= grow;
        }

        double rx2 = rx * rx, ry2 = ry * ry, px2 = px * px, py2 = py * py;
        double root = Math.Sqrt(Math.Max(0, ((rx2 * ry2) - (rx2 * py2) - (ry2 * px2)) / ((rx2 * py2) + (ry2 * px2))));
        if (large == sweep)
        {
            root = -root;
        }

        double ccx = root * rx * py / ry, ccy = -root * ry * px / rx;
        double centreX = (cos * ccx) - (sin * ccy) + ((x0 + x) / 2), centreY = (sin * ccx) + (cos * ccy) + ((y0 + y) / 2);
        double start = Math.Atan2((py - ccy) / ry, (px - ccx) / rx);
        double delta = Math.Atan2((-py - ccy) / ry, (-px - ccx) / rx) - start;
        if (sweep && delta < 0)
        {
            delta += 2 * Math.PI;
        }
        else if (!sweep && delta > 0)
        {
            delta -= 2 * Math.PI;
        }

        int parts = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-9));
        double step = delta / parts, k = 4.0 / 3 * Math.Tan(step / 4);
        (double X, double Y) At(double angle) => (centreX + (rx * Math.Cos(angle) * cos) - (ry * Math.Sin(angle) * sin), centreY + (rx * Math.Cos(angle) * sin) + (ry * Math.Sin(angle) * cos));
        (double X, double Y) Along(double angle) => ((-rx * Math.Sin(angle) * cos) - (ry * Math.Cos(angle) * sin), (-rx * Math.Sin(angle) * sin) + (ry * Math.Cos(angle) * cos));
        for (int n = 0; n < parts; n++)
        {
            double a = start + (n * step), b = a + step;
            var p1 = At(a);
            var p2 = At(b);
            var d1 = Along(a);
            var d2 = Along(b);
            var end = n == parts - 1 ? (X: x, Y: y) : p2; // the last piece ends exactly where the data says
            result.Add(PathSegment.Curve(p1.X + (k * d1.X), p1.Y + (k * d1.Y), p2.X - (k * d2.X), p2.Y - (k * d2.Y), end.X, end.Y));
        }
    }

    /// <summary>The smallest box around an outline (its curves measured where they turn, not by their control points); null for an empty one.</summary>
    public static (double MinX, double MinY, double MaxX, double MaxY)? Bounds(IReadOnlyList<PathSegment> path)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        double cx = 0, cy = 0;
        void Take(double x, double y)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        foreach (var s in path)
        {
            switch (s.Kind)
            {
                case 'M':
                case 'L':
                    Take(s.X, s.Y);
                    break;
                case 'C':
                    Take(s.X, s.Y);
                    foreach (double t in Turns(cx, s.X1, s.X2, s.X).Concat(Turns(cy, s.Y1, s.Y2, s.Y)))
                    {
                        double u = 1 - t;
                        Take((u * u * u * cx) + (3 * u * u * t * s.X1) + (3 * u * t * t * s.X2) + (t * t * t * s.X),
                             (u * u * u * cy) + (3 * u * u * t * s.Y1) + (3 * u * t * t * s.Y2) + (t * t * t * s.Y));
                    }

                    break;
            }

            if (s.Kind != 'Z')
            {
                cx = s.X;
                cy = s.Y;
            }
        }

        return minX > maxX ? null : (minX, minY, maxX, maxY);
    }

    /// <summary>Where along a curve (0 to 1) one coordinate stops growing or shrinking.</summary>
    private static IEnumerable<double> Turns(double p0, double p1, double p2, double p3)
    {
        double a = -p0 + (3 * p1) - (3 * p2) + p3, b = 2 * (p0 - (2 * p1) + p2), c = p1 - p0;
        if (Math.Abs(a) < 1e-12)
        {
            if (Math.Abs(b) > 1e-12)
            {
                double t = -c / b;
                if (t > 0 && t < 1)
                {
                    yield return t;
                }
            }

            yield break;
        }

        double disc = (b * b) - (4 * a * c);
        if (disc < 0)
        {
            yield break;
        }

        double root = Math.Sqrt(disc);
        foreach (double t in new[] { (-b + root) / (2 * a), (-b - root) / (2 * a) })
        {
            if (t > 0 && t < 1)
            {
                yield return t;
            }
        }
    }

    /// <summary>
    /// The outline as runs of straight lines after <paramref name="matrix"/>, no farther than
    /// <paramref name="tolerance"/> from the curves; each run says whether it closes.
    /// </summary>
    internal static List<(List<(double X, double Y)> Points, bool Closed)> Flatten(IReadOnlyList<PathSegment> path, Matrix2 matrix, double tolerance)
    {
        var runs = new List<(List<(double X, double Y)> Points, bool Closed)>();
        List<(double X, double Y)>? run = null;
        (double X, double Y) start = default;
        void End(bool closed)
        {
            if (run is { Count: > 0 })
            {
                runs.Add((run, closed));
            }

            run = null;
        }

        foreach (var raw in path)
        {
            var s = raw.Transformed(matrix);
            switch (s.Kind)
            {
                case 'M':
                    End(false);
                    run = [(s.X, s.Y)];
                    start = (s.X, s.Y);
                    break;
                case 'L':
                    run ??= [start];
                    run.Add((s.X, s.Y));
                    break;
                case 'C':
                {
                    run ??= [start];
                    var p0 = run[^1];
                    double ddx = Math.Max(Math.Abs(p0.X - (2 * s.X1) + s.X2), Math.Abs(s.X1 - (2 * s.X2) + s.X));
                    double ddy = Math.Max(Math.Abs(p0.Y - (2 * s.Y1) + s.Y2), Math.Abs(s.Y1 - (2 * s.Y2) + s.Y));
                    int steps = Math.Clamp((int)Math.Ceiling(Math.Sqrt(0.75 * Math.Sqrt((ddx * ddx) + (ddy * ddy)) / tolerance)), 1, 200);
                    for (int n = 1; n <= steps; n++)
                    {
                        double t = (double)n / steps, u = 1 - t;
                        run.Add(((u * u * u * p0.X) + (3 * u * u * t * s.X1) + (3 * u * t * t * s.X2) + (t * t * t * s.X),
                                 (u * u * u * p0.Y) + (3 * u * u * t * s.Y1) + (3 * u * t * t * s.Y2) + (t * t * t * s.Y)));
                    }

                    break;
                }

                case 'Z':
                    if (run is not null)
                    {
                        var first = run[0];
                        End(true);
                        start = first;
                    }

                    break;
            }
        }

        End(false);
        return runs;
    }
}
