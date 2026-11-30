using System.Buffers.Binary;
using System.Text;

namespace AccessibleDocWriter.Core.Pdf;

/// <summary>
/// An sRGB colour profile built from the standard's own numbers, so the app ships no profile
/// file. PDF/A asks every file to say what its colours mean; this profile is that statement: an
/// ICC version 2 display profile with the sRGB primaries (adapted to D50, as profiles store them)
/// and the sRGB tone curve as a table.
/// </summary>
internal static class SrgbProfile
{
    public const string Name = "sRGB IEC61966-2.1";

    private static byte[]? cached;

    public static byte[] Bytes => cached ??= Build();

    private static byte[] Build()
    {
        var tags = new List<(string Tag, byte[] Data)>
        {
            ("desc", Description(Name)),
            ("cprt", TextTag("No copyright, use freely")),
            ("wtpt", Xyz(0.9505, 1.0, 1.0891)),
            ("rXYZ", Xyz(0.4360, 0.2225, 0.0139)),
            ("gXYZ", Xyz(0.3851, 0.7169, 0.0971)),
            ("bXYZ", Xyz(0.1431, 0.0606, 0.7141)),
            ("rTRC", Curve()),
        };

        // The three channels share one curve: gTRC and bTRC point at rTRC's data.
        string[] shared = ["gTRC", "bTRC"];
        int count = tags.Count + shared.Length;
        int at = 128 + 4 + count * 12;
        var offsets = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
        foreach (var (tag, data) in tags)
        {
            offsets[tag] = (at, data.Length);
            at += (data.Length + 3) & ~3;
        }

        var profile = new byte[at];
        BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)profile.Length);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(8), 0x02100000);   // version 2.1
        Encoding.ASCII.GetBytes("mntrRGB XYZ ").CopyTo(profile, 12);            // display device, RGB data, XYZ connection space
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(24), 2026);        // created: a fixed date, so the bytes never change
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(28), 1);
        Encoding.ASCII.GetBytes("acsp").CopyTo(profile, 36);
        S15(profile, 68, 0.9642);                                               // the connection space's white: D50
        S15(profile, 72, 1.0);
        S15(profile, 76, 0.8249);

        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(128), (uint)count);
        int entry = 132;
        void Entry(string tag, string dataOf)
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(profile, entry);
            BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(entry + 4), (uint)offsets[dataOf].Offset);
            BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(entry + 8), (uint)offsets[dataOf].Length);
            entry += 12;
        }

        foreach (var (tag, data) in tags)
        {
            Entry(tag, tag);
            data.CopyTo(profile, offsets[tag].Offset);
        }

        foreach (var tag in shared)
        {
            Entry(tag, "rTRC");
        }

        return profile;
    }

    private static void S15(byte[] target, int at, double value) =>
        BinaryPrimitives.WriteInt32BigEndian(target.AsSpan(at), (int)Math.Round(value * 65536));

    private static byte[] Xyz(double x, double y, double z)
    {
        var data = new byte[20];
        Encoding.ASCII.GetBytes("XYZ ").CopyTo(data, 0);
        S15(data, 8, x);
        S15(data, 12, y);
        S15(data, 16, z);
        return data;
    }

    private static byte[] TextTag(string text)
    {
        var data = new byte[8 + text.Length + 1];
        Encoding.ASCII.GetBytes("text").CopyTo(data, 0);
        Encoding.ASCII.GetBytes(text).CopyTo(data, 8);
        return data;
    }

    /// <summary>The version 2 description tag: the ASCII name, then empty Unicode and Macintosh names.</summary>
    private static byte[] Description(string text)
    {
        var data = new byte[8 + 4 + text.Length + 1 + 4 + 4 + 2 + 1 + 67];
        Encoding.ASCII.GetBytes("desc").CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), (uint)text.Length + 1);
        Encoding.ASCII.GetBytes(text).CopyTo(data, 12);
        return data;
    }

    /// <summary>The sRGB tone curve as 1024 sixteen-bit steps from encoded value to light.</summary>
    private static byte[] Curve()
    {
        const int Steps = 1024;
        var data = new byte[12 + Steps * 2];
        Encoding.ASCII.GetBytes("curv").CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), Steps);
        for (int i = 0; i < Steps; i++)
        {
            double v = i / (Steps - 1.0);
            double linear = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(12 + i * 2), (ushort)Math.Round(linear * 65535));
        }

        return data;
    }
}
