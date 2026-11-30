using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace AccessibleDocWriter.Core.Xml;

/// <summary>
/// Reads XML that came from outside: a part of a .docx, an SVG. Before the document is built, the
/// text is read through once and turned away when its elements are nested deeper than any real
/// file's are. The app walks such documents element inside element; a file built with tens of
/// thousands of levels would exhaust the stack, and that ends the program without a word.
/// </summary>
internal static class XmlGuard
{
    /// <summary>Real Word documents and logos stay well under 100 levels.</summary>
    public const int MostLevels = 256;

    /// <summary>The document, or an <see cref="XmlException"/> when it is not well-formed or nested too deeply.</summary>
    public static XDocument Load(byte[] data, XmlReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(settings);
        using (var probe = XmlReader.Create(new MemoryStream(data, writable: false), settings))
        {
            while (probe.Read())
            {
                if (probe.Depth > MostLevels)
                {
                    throw new XmlException("Its elements are nested more than " + MostLevels.ToString(System.Globalization.CultureInfo.InvariantCulture) + " levels deep.");
                }
            }
        }

        using var reader = XmlReader.Create(new MemoryStream(data, writable: false), settings);
        return XDocument.Load(reader, LoadOptions.None);
    }
}
