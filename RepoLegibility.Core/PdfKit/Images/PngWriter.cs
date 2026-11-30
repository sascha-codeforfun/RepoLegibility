using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace AccessibleDocWriter.Core.Images;

/// <summary>Writes pixels as a PNG file: eight bits each of red, green, blue and opacity, nothing else.</summary>
public static class PngWriter
{
    private static readonly uint[] Table = MakeTable();

    /// <summary><paramref name="rgba"/> is width × height × 4 bytes, row by row, the colours not multiplied by the opacity.</summary>
    public static byte[] Write(int width, int height, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width <= 0 || height <= 0 || rgba.Length != (long)width * height * 4)
        {
            throw new ArgumentException("The pixels do not match the size.", nameof(rgba));
        }

        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bits per channel
        header[9] = 6; // colour with opacity
        Chunk(file, "IHDR", header);

        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            int stride = width * 4;
            var line = new byte[stride + 1];
            for (int y = 0; y < height; y++)
            {
                // Each row as the difference to the pixel on its left (filter 1): smooth pictures pack far better so.
                line[0] = 1;
                int from = y * stride;
                for (int i = 0; i < stride; i++)
                {
                    line[i + 1] = (byte)(rgba[from + i] - (i >= 4 ? rgba[from + i - 4] : 0));
                }

                z.Write(line, 0, line.Length);
            }
        }

        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    private static void Chunk(Stream file, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        var name = System.Text.Encoding.ASCII.GetBytes(type);
        file.Write(name);
        file.Write(data);
        uint crc = Update(Update(0xFFFFFFFF, name), data) ^ 0xFFFFFFFF;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        file.Write(number);
    }

    private static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] MakeTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
