using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace AccessibleDocWriter.Core.Fonts;

/// <summary>A face found for a piece of text, and what has to be imitated because the family lacks it.</summary>
/// <param name="Face">The font file to draw with.</param>
/// <param name="FakeBold">The family has no bold face: the regular one is drawn with a thicker outline.</param>
/// <param name="FakeItalic">The family has no italic face: the upright one is drawn slanted.</param>
public readonly record struct FaceChoice(FontFace Face, bool FakeBold, bool FakeItalic);

/// <summary>
/// The fonts installed on this computer, found by reading the font files themselves: the system's
/// font folders are walked once, and each file is asked for its family name, whether it is bold and
/// whether it is italic. No font service is asked and no program is started. Only fonts whose
/// licence bits allow embedding are offered, since a PDF/A file must carry its fonts.
/// </summary>
public sealed class FontLibrary
{
    /// <summary>Asked, in this order, for a character the style's own family lacks.</summary>
    private static readonly string[] Others =
    [
        "Segoe UI", "Arial", "DejaVu Sans", "Liberation Sans", "Noto Sans", "Segoe UI Symbol", "Noto Sans Symbols",
        "Noto Sans Symbols2", "Noto Sans Math", "FreeSans", "Arial Unicode MS",
    ];

    /// <summary>
    /// A font with CFF outlines is embedded whole (only TrueType outlines are reduced to the glyphs
    /// used); above this size it is passed over, so one document does not grow by megabytes.
    /// </summary>
    private const long WholeFontLimit = 2 * 1024 * 1024;

    private static readonly object Gate = new();
    private static FontLibrary? system;

    private readonly List<FontFile> files;
    private readonly Dictionary<string, FontFace?> loaded = new(StringComparer.Ordinal);

    private sealed record FontFile(string Family, bool Bold, bool Italic, string Path);

    private FontLibrary(IEnumerable<string> folders)
    {
        files = Scan(folders);
    }

    /// <summary>The fonts installed on this computer (read once per run of the program).</summary>
    public static FontLibrary System
    {
        get
        {
            lock (Gate)
            {
                return system ??= new FontLibrary(SystemFolders());
            }
        }
    }

    /// <summary>For tests: the fonts in the given folders only.</summary>
    public static FontLibrary In(params string[] folders) => new(folders);

    /// <summary>The families that can be used: an upright regular face exists, loads, and may be embedded.</summary>
    public IReadOnlyList<string> Families
    {
        get
        {
            lock (Gate)
            {
                return files.Where(f => !f.Bold && !f.Italic).Select(f => f.Family)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(f => Face(f, false, false) is not null)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
    }

    /// <summary>True when the family can be used for a document.</summary>
    public bool Has(string family)
    {
        lock (Gate)
        {
            return Face(family, false, false) is not null;
        }
    }

    /// <summary>
    /// The face for a family in a weight and slant. Where the family has no such face, the nearest one
    /// is returned with a note of what to imitate. Null when the family cannot be used at all.
    /// </summary>
    public FaceChoice? Find(string family, bool bold, bool italic)
    {
        lock (Gate)
        {
            if (Face(family, bold, italic) is { } exact)
            {
                return new FaceChoice(exact, false, false);
            }

            if (italic && Face(family, bold, false) is { } upright)
            {
                return new FaceChoice(upright, false, true);
            }

            if (bold && Face(family, false, italic) is { } light)
            {
                return new FaceChoice(light, true, false);
            }

            return Face(family, false, false) is { } regular ? new FaceChoice(regular, bold, italic) : null;
        }
    }

    /// <summary>
    /// The faces to draw a text with, most wanted first: the family asked for, then the families that
    /// are asked for a character it lacks. Empty when this computer has none of them.
    /// </summary>
    public IReadOnlyList<FaceChoice> Chain(string family, bool bold, bool italic)
    {
        var chain = new List<FaceChoice>();
        foreach (var name in new[] { family }.Concat(Others))
        {
            if (Find(name, bold, italic) is { } choice && !chain.Any(c => ReferenceEquals(c.Face, choice.Face)))
            {
                chain.Add(choice);
            }
        }

        return chain;
    }

    private FontFace? Face(string family, bool bold, bool italic)
    {
        foreach (var file in files)
        {
            if (file.Bold != bold || file.Italic != italic || !string.Equals(file.Family, family, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!loaded.TryGetValue(file.Path, out var face))
            {
                try
                {
                    face = FontFace.Load(file.Path);
                    if (!face.MayEmbed)
                    {
                        face = null; // its licence forbids embedding: not for a PDF
                    }
                    else if (face.IsCff && new FileInfo(file.Path).Length > WholeFontLimit)
                    {
                        face = null; // could only be embedded whole, and is too large for that
                    }
                }
                catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or OverflowException)
                {
                    face = null;
                }

                loaded[file.Path] = face;
            }

            if (face is not null)
            {
                return face;
            }
        }

        return null;
    }

    /// <summary>Where fonts are installed: Windows' two folders, or the Linux folders (system-wide and the user's own).</summary>
    private static IEnumerable<string> SystemFolders()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
            yield break;
        }

        yield return "/usr/share/fonts";
        yield return "/usr/local/share/fonts";
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0)
        {
            yield return Path.Combine(home, ".local", "share", "fonts");
            yield return Path.Combine(home, ".fonts");
        }
    }

    /// <summary>Every single-font file under the folders, with its family, weight and slant, in a stable order.</summary>
    private static List<FontFile> Scan(IEnumerable<string> folders)
    {
        var found = new List<FontFile>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 };
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                continue;
            }

            List<string> paths;
            try
            {
                paths = Directory.EnumerateFiles(folder, "*", options)
                    .Where(p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var path in paths)
            {
                if (Peek(path) is { } font)
                {
                    found.Add(new FontFile(font.Family, font.Bold, font.Italic, path));
                }
            }
        }

        // TrueType outlines before CFF ones of the same family: only the former are reduced when embedded.
        return found.OrderBy(f => f.Path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
    }

    /// <summary>
    /// A font file's family name, weight and slant, from its head and name tables alone (a few small
    /// reads, not the whole file). Null for a collection or a file that is not a font.
    /// </summary>
    private static (string Family, bool Bold, bool Italic)? Peek(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
            var start = new byte[12];
            if (file.Read(start) < 12)
            {
                return null;
            }

            uint version = BinaryPrimitives.ReadUInt32BigEndian(start);
            if (version is not (0x00010000 or 0x74727565 or 0x4F54544F))
            {
                return null;
            }

            int count = BinaryPrimitives.ReadUInt16BigEndian(start.AsSpan(4));
            var directory = new byte[count * 16];
            if (count == 0 || count > 200 || file.Read(directory) < directory.Length)
            {
                return null;
            }

            byte[]? Table(string tag, int limit)
            {
                for (int i = 0; i < count; i++)
                {
                    if (Encoding.ASCII.GetString(directory, i * 16, 4) != tag)
                    {
                        continue;
                    }

                    long offset = BinaryPrimitives.ReadUInt32BigEndian(directory.AsSpan(i * 16 + 8));
                    long length = Math.Min(BinaryPrimitives.ReadUInt32BigEndian(directory.AsSpan(i * 16 + 12)), limit);
                    if (offset + length > file.Length)
                    {
                        return null;
                    }

                    var bytes = new byte[length];
                    file.Position = offset;
                    return file.Read(bytes) == bytes.Length ? bytes : null;
                }

                return null;
            }

            var head = Table("head", 54);
            var name = Table("name", 1 << 20);
            if (head is null || head.Length < 46 || name is null || name.Length < 6)
            {
                return null;
            }

            int macStyle = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(44));
            int names = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(2)), strings = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(4));
            string? family = null;
            for (int i = 0; i < names; i++)
            {
                int rec = 6 + i * 12;
                if (rec + 12 > name.Length || BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(rec + 6)) != 1)
                {
                    continue;
                }

                int platform = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(rec));
                int language = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(rec + 4));
                int length = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(rec + 8));
                int at = strings + BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(rec + 10));
                if (at + length > name.Length || length == 0)
                {
                    continue;
                }

                if (platform == 3)
                {
                    var text = Encoding.BigEndianUnicode.GetString(name, at, length & ~1);
                    if (language == 0x0409)
                    {
                        family = text;
                        break;
                    }

                    family ??= text;
                }
                else if (platform == 1 && language == 0)
                {
                    family ??= Encoding.Latin1.GetString(name, at, length);
                }
            }

            return family is null ? null : (family, (macStyle & 1) != 0, (macStyle & 2) != 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
