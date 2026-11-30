using System.Globalization;

namespace AccessibleDocWriter.Core.Svg;

/// <summary>
/// A 2D transform in SVG's order: x' = A·x + C·y + E, y' = B·x + D·y + F.
/// </summary>
public readonly record struct Matrix2(double A, double B, double C, double D, double E, double F)
{
    public static readonly Matrix2 Identity = new(1, 0, 0, 1, 0, 0);

    /// <summary>The transform that applies <paramref name="inner"/> first and <paramref name="outer"/> after it.</summary>
    public static Matrix2 operator *(Matrix2 outer, Matrix2 inner) => new(
        (outer.A * inner.A) + (outer.C * inner.B),
        (outer.B * inner.A) + (outer.D * inner.B),
        (outer.A * inner.C) + (outer.C * inner.D),
        (outer.B * inner.C) + (outer.D * inner.D),
        (outer.A * inner.E) + (outer.C * inner.F) + outer.E,
        (outer.B * inner.E) + (outer.D * inner.F) + outer.F);

    public static Matrix2 Multiply(Matrix2 left, Matrix2 right) => left * right;

    public (double X, double Y) Apply(double x, double y) => ((A * x) + (C * y) + E, (B * x) + (D * y) + F);

    public double Determinant => (A * D) - (B * C);

    /// <summary>By how much lengths grow on average: 1 for a move or a turn.</summary>
    public double Scale => Math.Sqrt(Math.Abs(Determinant));

    /// <summary>The transform back; null when this one flattens everything onto a line.</summary>
    public Matrix2? Inverse()
    {
        double det = Determinant;
        if (Math.Abs(det) < 1e-12)
        {
            return null;
        }

        return new Matrix2(D / det, -B / det, -C / det, A / det, ((C * F) - (D * E)) / det, ((B * E) - (A * F)) / det);
    }
}

/// <summary>One step of an outline: 'M' move, 'L' line, 'C' curve (two control points and the end), 'Z' close.</summary>
public readonly record struct PathSegment(char Kind, double X1, double Y1, double X2, double Y2, double X, double Y)
{
    public static PathSegment Move(double x, double y) => new('M', 0, 0, 0, 0, x, y);

    public static PathSegment Line(double x, double y) => new('L', 0, 0, 0, 0, x, y);

    public static PathSegment Curve(double x1, double y1, double x2, double y2, double x, double y) => new('C', x1, y1, x2, y2, x, y);

    public static readonly PathSegment Close = new('Z', 0, 0, 0, 0, 0, 0);

    public PathSegment Transformed(Matrix2 m)
    {
        if (Kind == 'Z')
        {
            return this;
        }

        var (x, y) = m.Apply(X, Y);
        if (Kind != 'C')
        {
            return new PathSegment(Kind, 0, 0, 0, 0, x, y);
        }

        var (x1, y1) = m.Apply(X1, Y1);
        var (x2, y2) = m.Apply(X2, Y2);
        return new PathSegment('C', x1, y1, x2, y2, x, y);
    }
}

/// <summary>What a shape is filled or outlined with.</summary>
public abstract record SvgPaint;

/// <summary>One colour.</summary>
public sealed record SvgColor(byte R, byte G, byte B) : SvgPaint;

/// <summary>A colour at a place along a gradient (0 at its start, 1 at its end).</summary>
public readonly record struct SvgStop(double Offset, byte R, byte G, byte B);

/// <summary>
/// A colour run. Linear: from (X0, Y0) to (X1, Y1). Radial: circles growing from the focus
/// (X0, Y0) to the circle around (X1, Y1) with <see cref="Radius"/>. The coordinates are the
/// gradient's own; <see cref="Matrix"/> takes them into the space the shape's outline is in.
/// Before the first stop and after the last, the end colours go on.
/// </summary>
public sealed record SvgGradient(bool Radial, double X0, double Y0, double X1, double Y1, double Radius, Matrix2 Matrix, IReadOnlyList<SvgStop> Stops) : SvgPaint;

public abstract class SvgNode
{
}

/// <summary>An outline with its paint. The outline is in the shape's own space; <see cref="Transform"/> takes it into the drawing's.</summary>
public sealed class SvgShape : SvgNode
{
    public required IReadOnlyList<PathSegment> Path { get; init; }

    public required Matrix2 Transform { get; init; }

    public bool EvenOdd { get; init; }

    public SvgPaint? Fill { get; init; }

    public SvgPaint? Stroke { get; init; }

    public double FillOpacity { get; init; } = 1;

    public double StrokeOpacity { get; init; } = 1;

    public double StrokeWidth { get; init; } = 1;

    /// <summary>0 butt, 1 round, 2 square.</summary>
    public int LineCap { get; init; }

    /// <summary>0 miter, 1 round, 2 bevel.</summary>
    public int LineJoin { get; init; }

    public double MiterLimit { get; init; } = 4;
}

/// <summary>An outline everything inside a group is cut to, in the drawing's space.</summary>
public sealed record SvgClip(IReadOnlyList<PathSegment> Path, bool EvenOdd);

/// <summary>
/// Shapes drawn together first and then, as one picture: blurred, cut to the clips, and faded.
/// In that order, as SVG has it.
/// </summary>
public sealed class SvgGroup : SvgNode
{
    public List<SvgNode> Children { get; } = [];

    public double Opacity { get; init; } = 1;

    /// <summary>The blur's standard deviation in the drawing's units; 0 for none.</summary>
    public double Blur { get; init; }

    public IReadOnlyList<SvgClip> Clips { get; init; } = [];
}

/// <summary>An SVG that can be drawn: its view box and what is in it, back to front.</summary>
public sealed class SvgDrawing
{
    public required double MinX { get; init; }

    public required double MinY { get; init; }

    public required double Width { get; init; }

    public required double Height { get; init; }

    public required SvgGroup Root { get; init; }

    /// <summary>True when some part is blurred: that part is a bitmap in the PDF, the rest stays outlines.</summary>
    public bool HasBlur => Any(Root, g => g.Blur > 0);

    private static bool Any(SvgGroup group, Func<SvgGroup, bool> test) =>
        test(group) || group.Children.OfType<SvgGroup>().Any(child => Any(child, test));

    internal static string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
