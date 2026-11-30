using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace AccessibleDocWriter.Core.Images;

public enum ImageFormat
{
    Unknown,
    Png,
    Jpeg,
}

/// <summary>
/// A picture ready for a PDF: either a JPEG kept as it is (a PDF shows JPEG data directly), or
/// pixels at eight bits per channel with their transparency apart, as a PDF stores them.
/// </summary>
public sealed class PixelImage
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    /// <summary>One channel (grey) or three (red, green, blue).</summary>
    public required int Channels { get; init; }

    /// <summary>The JPEG file, when the picture is one; else null.</summary>
    public byte[]? Jpeg { get; init; }

    /// <summary>Width × height × channels bytes, row by row; null for a JPEG.</summary>
    public byte[]? Pixels { get; init; }

    /// <summary>Width × height bytes of opacity; null when every pixel is opaque.</summary>
    public byte[]? Alpha { get; init; }
}

/// <summary>
/// Reads PNG and JPEG files, the two formats the app takes: a PNG is decoded here (every colour
/// type and bit depth, interlaced or not), a JPEG is only measured. Throws
/// <see cref="FormatException"/> with the reason in plain words for anything else.
/// </summary>
public static class ImageReader
{
    /// <summary>More pixels than this is not a logo or a diagram for a short document.</summary>
    private const long MaxPixels = 64L * 1024 * 1024;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static ImageFormat Detect(ReadOnlySpan<byte> data) =>
        data.Length >= 8 && data[..8].SequenceEqual(PngSignature) ? ImageFormat.Png
        : data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF ? ImageFormat.Jpeg
        : ImageFormat.Unknown;

    /// <summary>The largest picture file handed on to be converted.</summary>
    public const int LargestConvertible = 64 * 1024 * 1024;

    /// <summary>
    /// What kind of picture a file is, by its first bytes and never by its name: "PNG", "JPEG", "GIF",
    /// "BMP", "TIFF", "WebP", "HEIF" (which covers HEIC and AVIF), "ICO"; null for anything else, and
    /// for a file too small or too large to be handed on at all.
    /// </summary>
    public static string? KindOf(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16 || data.Length > LargestConvertible)
        {
            return null;
        }

        return Detect(data) switch
        {
            ImageFormat.Png => "PNG",
            ImageFormat.Jpeg => "JPEG",
            _ => data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8) ? "GIF"
                : data[..4].SequenceEqual("II*\0"u8) || data[..4].SequenceEqual("MM\0*"u8) ? "TIFF"
                : data[0] == (byte)'B' && data[1] == (byte)'M' && data[14] is 12 or 40 or 52 or 56 or 64 or 108 or 124 && data[15] == 0 ? "BMP"
                : data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8) ? "WebP"
                : data[4..8].SequenceEqual("ftyp"u8) ? "HEIF"
                : data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0 ? "ICO"
                : null,
        };
    }

    /// <summary>
    /// True for the kinds the app takes without being told to: PNG, JPEG and GIF. They are what
    /// pictures for documents come in, and small and simple to read. (A JPEG or PNG the app cannot
    /// hold as it is, CMYK say, and every GIF, is converted to PNG by Windows' decoder for that kind.)
    /// Everything else — BMP and TIFF, which are large and slow to convert, and whatever further
    /// formats the codecs installed on a computer read — is taken only when the user has said so
    /// in the settings, and never from a file Windows marks as downloaded.
    /// </summary>
    public static bool IsEverydayKind(string? kind) => kind is "PNG" or "JPEG" or "GIF";

    /// <summary>The picture's size in pixels without decoding it; false when the file is not a usable PNG or JPEG.</summary>
    public static bool TryGetSize(byte[] data, out int width, out int height)
    {
        width = height = 0;
        try
        {
            switch (Detect(data))
            {
                case ImageFormat.Png when data.Length >= 24:
                    width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16));
                    height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20));
                    return width > 0 && height > 0;
                case ImageFormat.Jpeg:
                    (width, height, _) = JpegFrame(data);
                    return true;
                default:
                    return false;
            }
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Null when the picture can go into a document; else why not, in plain words.</summary>
    public static string? Problem(byte[] data)
    {
        try
        {
            Read(data);
            return null;
        }
        catch (FormatException ex)
        {
            return ex.Message;
        }
    }

    public static PixelImage Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        switch (Detect(data))
        {
            case ImageFormat.Jpeg:
                try
                {
                    var (width, height, channels) = JpegFrame(data);
                    return new PixelImage { Width = width, Height = height, Channels = channels, Jpeg = data };
                }
                catch (Exception ex) when (ex is not FormatException)
                {
                    throw new FormatException("The JPEG file is damaged and cannot be read.", ex);
                }
            case ImageFormat.Png:
                try
                {
                    return ReadPng(data);
                }
                catch (Exception ex) when (ex is not FormatException)
                {
                    // Damaged or built to mislead: whatever the reason, the picture is not used.
                    throw new FormatException("The PNG file is damaged and cannot be read.", ex);
                }

            default:
                throw new FormatException("The picture is neither a PNG nor a JPEG file.");
        }
    }

    // ── JPEG ─────────────────────────────────────────────────────────────────

    /// <summary>Width, height and channel count from the JPEG's frame header.</summary>
    private static (int Width, int Height, int Channels) JpegFrame(byte[] data)
    {
        int at = 2;
        while (at + 4 <= data.Length)
        {
            if (data[at] != 0xFF)
            {
                at++;
                continue;
            }

            byte marker = data[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD8))
            {
                at += 2;
                continue;
            }

            if (marker == 0xD9 || marker == 0xDA)
            {
                break;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at + 2));
            bool frame = marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
            if (frame)
            {
                if (at + 10 > data.Length)
                {
                    break;
                }

                int precision = data[at + 4];
                int height = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at + 5));
                int width = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at + 7));
                int channels = data[at + 9];
                if (precision != 8)
                {
                    throw new FormatException("The JPEG has more than 8 bits per channel; save it as an ordinary JPEG or as PNG.");
                }

                if (channels == 4)
                {
                    throw new FormatException("The JPEG is in CMYK, a print colour model; save it in RGB or as PNG.");
                }

                if (channels is not (1 or 3) || width == 0 || height == 0)
                {
                    throw new FormatException("The JPEG file has an unusual structure and cannot be used.");
                }

                if ((long)width * height > MaxPixels)
                {
                    throw new FormatException("The picture is too large (more than 64 million pixels).");
                }

                return (width, height, channels);
            }

            at += 2 + length;
        }

        throw new FormatException("The JPEG file is damaged: it has no frame header.");
    }

    // ── PNG ──────────────────────────────────────────────────────────────────

    private static PixelImage ReadPng(byte[] data)
    {
        int width = 0, height = 0, depth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null, transparency = null;
        using var packed = new MemoryStream();
        int at = 8;
        bool header = false;
        while (at + 12 <= data.Length)
        {
            int length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at)));
            string type = Encoding.ASCII.GetString(data, at + 4, 4);
            int body = at + 8;
            if (length < 0 || body + length + 4 > data.Length)
            {
                throw new FormatException("The PNG file is cut off.");
            }

            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body));
                    height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body + 4));
                    depth = data[body + 8];
                    colorType = data[body + 9];
                    interlace = data[body + 12];
                    header = true;
                    break;
                case "PLTE":
                    palette = data.AsSpan(body, length).ToArray();
                    break;
                case "tRNS":
                    transparency = data.AsSpan(body, length).ToArray();
                    break;
                case "IDAT":
                    packed.Write(data, body, length);
                    break;
            }

            if (type == "IEND")
            {
                break;
            }

            at = body + length + 4;
        }

        if (!header || width <= 0 || height <= 0)
        {
            throw new FormatException("The PNG file has no valid header.");
        }

        if ((long)width * height > MaxPixels)
        {
            throw new FormatException("The picture is too large (more than 64 million pixels).");
        }

        int samples = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new FormatException("The PNG file uses an unknown colour type.") };
        if (depth is not (1 or 2 or 4 or 8 or 16) || (colorType == 3 && (depth == 16 || palette is null)))
        {
            throw new FormatException("The PNG file uses an unsupported bit depth.");
        }

        // The packed data unpacks to the picture's rows and no more. A file whose few bytes unpack to
        // gigabytes is stopped at what its stated size can need (an interlaced picture a little more).
        long rowBytes = (((long)width * samples * depth) + 7) / 8;
        long most = (((rowBytes + 1) * height) * 2) + 4096;
        packed.Position = 0;
        using var raw = new MemoryStream();
        using (var inflate = new ZLibStream(packed, CompressionMode.Decompress))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = inflate.Read(buffer, 0, buffer.Length)) > 0)
            {
                raw.Write(buffer, 0, read);
                if (raw.Length > most)
                {
                    throw new FormatException("The PNG file holds far more data than a picture of its size has; it is not read.");
                }
            }
        }

        // Each pixel as up to four 8-bit samples straight from the file's own layout.
        var samplesOut = new byte[checked(width * height * samples)];
        byte[] stream = raw.ToArray();
        int pos = 0;
        if (interlace == 0)
        {
            ReadPass(stream, ref pos, width, height, samples, depth, (x, y, s, v) => samplesOut[(y * width + x) * samples + s] = v);
        }
        else
        {
            int[] x0 = [0, 4, 0, 2, 0, 1, 0], y0 = [0, 0, 4, 0, 2, 0, 1], dx = [8, 8, 4, 4, 2, 2, 1], dy = [8, 8, 8, 4, 4, 2, 2];
            for (int pass = 0; pass < 7; pass++)
            {
                int pw = (width - x0[pass] + dx[pass] - 1) / dx[pass], ph = (height - y0[pass] + dy[pass] - 1) / dy[pass];
                if (pw <= 0 || ph <= 0)
                {
                    continue;
                }

                int p = pass;
                ReadPass(stream, ref pos, pw, ph, samples, depth,
                    (x, y, s, v) => samplesOut[((y0[p] + y * dy[p]) * width + x0[p] + x * dx[p]) * samples + s] = v);
            }
        }

        bool grey = colorType is 0 or 4;
        int channels = grey ? 1 : 3;
        var pixels = new byte[width * height * channels];
        byte[]? alpha = colorType is 4 or 6 || transparency is not null ? new byte[width * height] : null;
        int scale = depth switch { 1 => 255, 2 => 85, 4 => 17, _ => 1 };
        for (int i = 0; i < width * height; i++)
        {
            switch (colorType)
            {
                case 0:
                    pixels[i] = (byte)(samplesOut[i] * scale);
                    if (alpha is not null)
                    {
                        // tRNS names the one grey value that is fully transparent (as a 16-bit number).
                        int key = transparency!.Length >= 2 ? BinaryPrimitives.ReadUInt16BigEndian(transparency) : -1;
                        int value = depth == 16 ? samplesOut[i] * 257 : samplesOut[i];
                        alpha[i] = (byte)(value == key ? 0 : 255);
                    }

                    break;
                case 2:
                    pixels[i * 3] = samplesOut[i * 3];
                    pixels[i * 3 + 1] = samplesOut[i * 3 + 1];
                    pixels[i * 3 + 2] = samplesOut[i * 3 + 2];
                    if (alpha is not null)
                    {
                        bool match = transparency!.Length >= 6
                            && (byte)(BinaryPrimitives.ReadUInt16BigEndian(transparency) >> (depth == 16 ? 8 : 0)) == samplesOut[i * 3]
                            && (byte)(BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2)) >> (depth == 16 ? 8 : 0)) == samplesOut[i * 3 + 1]
                            && (byte)(BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(4)) >> (depth == 16 ? 8 : 0)) == samplesOut[i * 3 + 2];
                        alpha[i] = (byte)(match ? 0 : 255);
                    }

                    break;
                case 3:
                    int index = samplesOut[i];
                    if (index * 3 + 2 < palette!.Length)
                    {
                        pixels[i * 3] = palette[index * 3];
                        pixels[i * 3 + 1] = palette[index * 3 + 1];
                        pixels[i * 3 + 2] = palette[index * 3 + 2];
                    }

                    if (alpha is not null)
                    {
                        alpha[i] = index < transparency!.Length ? transparency[index] : (byte)255;
                    }

                    break;
                case 4:
                    pixels[i] = samplesOut[i * 2];
                    alpha![i] = samplesOut[i * 2 + 1];
                    break;
                default:
                    pixels[i * 3] = samplesOut[i * 4];
                    pixels[i * 3 + 1] = samplesOut[i * 4 + 1];
                    pixels[i * 3 + 2] = samplesOut[i * 4 + 2];
                    alpha![i] = samplesOut[i * 4 + 3];
                    break;
            }
        }

        if (alpha is not null && Array.TrueForAll(alpha, a => a == 255))
        {
            alpha = null;
        }

        return new PixelImage { Width = width, Height = height, Channels = channels, Pixels = pixels, Alpha = alpha };
    }

    /// <summary>
    /// Undoes the row filters of one pass and hands out every sample reduced to eight bits (a 16-bit
    /// sample gives its high byte; a 1-, 2- or 4-bit sample is handed out as the small number it is).
    /// </summary>
    private static void ReadPass(byte[] stream, ref int pos, int width, int height, int samples, int depth, Action<int, int, int, byte> put)
    {
        int bitsPerPixel = samples * depth;
        int bytesPerPixel = Math.Max(1, bitsPerPixel / 8);
        int rowBytes = (width * bitsPerPixel + 7) / 8;
        var previous = new byte[rowBytes];
        var row = new byte[rowBytes];
        for (int y = 0; y < height; y++)
        {
            if (pos + 1 + rowBytes > stream.Length)
            {
                throw new FormatException("The PNG file is cut off.");
            }

            int filter = stream[pos++];
            Array.Copy(stream, pos, row, 0, rowBytes);
            pos += rowBytes;
            for (int i = 0; i < rowBytes; i++)
            {
                int a = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0, b = previous[i], c = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                int add = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new FormatException("The PNG file uses an unknown row filter."),
                };
                row[i] = (byte)(row[i] + add);
            }

            for (int x = 0; x < width; x++)
            {
                for (int s = 0; s < samples; s++)
                {
                    byte value;
                    if (depth == 8)
                    {
                        value = row[x * samples + s];
                    }
                    else if (depth == 16)
                    {
                        value = row[(x * samples + s) * 2];
                    }
                    else
                    {
                        int bit = (x * samples + s) * depth;
                        value = (byte)((row[bit / 8] >> (8 - depth - bit % 8)) & ((1 << depth) - 1));
                    }

                    put(x, y, s, value);
                }
            }

            (previous, row) = (row, previous);
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
