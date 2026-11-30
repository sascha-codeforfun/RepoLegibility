using AccessibleDocWriter.Core.Images;
using AccessibleDocWriter.Core.Model;

namespace AccessibleDocWriter.Core.Svg;

/// <summary>
/// Makes a document picture from an SVG file. The picture keeps the SVG itself, which the PDF
/// draws as outlines and the .docx stores as it is, and a PNG drawn from it here: the copy a
/// .docx must carry beside an SVG, and what the page shows.
/// </summary>
public static class SvgPicture
{
    /// <summary>The longer side of the PNG copy, in pixels.</summary>
    public const int CopySide = 1024;

    private const double MmPerPixel = 25.4 / 96;

    /// <summary>The picture, or null with the reason the SVG cannot be used.</summary>
    public static (DocImage? Image, string Problem) Create(byte[] svg)
    {
        var (drawing, problem) = SvgReader.Read(svg);
        if (drawing is null)
        {
            return (null, problem);
        }

        byte[] png;
        try
        {
            var (width, height) = CopySize(drawing);
            png = PngWriter.Write(width, height, SvgRaster.Render(drawing, width, height));
        }
        catch (Exception ex) when (ex is ArithmeticException or ArgumentException or InvalidOperationException or IndexOutOfRangeException or OutOfMemoryException)
        {
            // Numbers no drawing has: the file is not used, and nothing else is affected.
            return (null, "The SVG could not be drawn (" + ex.GetType().Name + "). Export it as PNG instead.");
        }

        // The SVG's own size, read as pixels at 96 to the inch, is the size it has on the page until one is set.
        return (new DocImage { Data = png, Svg = svg, WidthMm = Math.Round(drawing.Width * MmPerPixel, 1) }, string.Empty);
    }

    /// <summary>The width an SVG has by its own file, in millimetres; null when it does not read.</summary>
    public static double? OwnWidthMm(byte[] svg) =>
        SvgReader.Read(svg).Drawing is { } drawing ? Math.Round(drawing.Width * MmPerPixel, 1) : null;

    /// <summary>The pixels of the PNG copy: the drawing's shape, its longer side <see cref="CopySide"/>.</summary>
    public static (int Width, int Height) CopySize(SvgDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        double scale = CopySide / Math.Max(drawing.Width, drawing.Height);
        return (Math.Max(1, (int)Math.Round(drawing.Width * scale)), Math.Max(1, (int)Math.Round(drawing.Height * scale)));
    }
}
