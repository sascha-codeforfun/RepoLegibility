using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace AccessibleDocWriter.Core.Model;

/// <summary>
/// A fingerprint of everything a document says: its properties, its blocks, its pictures, its
/// header and footer, and its style sheet's look. Two documents with the same fingerprint are
/// saved as the same file, so "has it changed since it was saved" is a comparison of two
/// fingerprints and does not depend on which events an editor happened to raise.
/// </summary>
public static class DocumentSignature
{
    /// <summary>A picture's own fingerprint, worked out once per picture.</summary>
    private static readonly ConditionalWeakTable<byte[], string> Pictures = new();

    public static string Of(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sb = new StringBuilder();
        void Field(string? value) => sb.Append(value?.Length ?? -1).Append(':').Append(value).Append('\n');
        void Picture(DocImage? image)
        {
            if (image is null)
            {
                sb.Append("-\n");
                return;
            }

            if (!Pictures.TryGetValue(image.Data, out var hash))
            {
                hash = Convert.ToHexString(SHA256.HashData(image.Data));
                Pictures.AddOrUpdate(image.Data, hash);
            }

            sb.Append(hash).Append('|').Append(image.Decorative).Append('|').Append(image.WidthMm?.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            Field(image.Decorative ? null : image.Alt?.Trim());
        }

        void Runs(IEnumerable<Inline> inlines)
        {
            Inline? previous = null;
            foreach (var inline in inlines)
            {
                if (inline.Note is { } note)
                {
                    // A footnote: where it stands and what it says.
                    sb.Append('\u0003');
                    Runs(note.Where(n => !n.IsNote));
                    sb.Append('\u0004');
                    previous = null;
                    continue;
                }

                if (inline.Text.Length == 0)
                {
                    continue;
                }

                if (previous is null || !previous.SameLookAs(inline))
                {
                    sb.Append('\u0001').Append(inline.Strong).Append(inline.Emphasis).Append('|').Append(inline.Language).Append('|').Append(inline.Link).Append('|').Append(inline.LinkDescription).Append('\u0002');
                }

                sb.Append(inline.Text);
                previous = inline;
            }
        }

        Field(document.Title);
        Field(document.Language);
        Field(document.Description);
        Field(document.Author);
        Field(document.Keywords);
        sb.Append(document.Footer.ShowTitle).Append(document.Footer.ShowPageNumbers).Append('\n');
        Picture(document.Header.Left);
        Picture(document.Header.Center);
        Picture(document.Header.Right);

        // The style sheet's name is how it is stored on this computer, not part of the document.
        var sheet = document.Styles.Clone();
        sheet.Name = string.Empty;
        Field(sheet.ToJson());

        foreach (var block in document.Blocks)
        {
            if (block.IsEmpty)
            {
                continue; // an empty block is not saved, so adding or removing one changes nothing
            }

            sb.Append(block.Kind).Append(block.Kind == BlockKind.Heading || block.IsListItem ? block.Level : 1).Append('\n');
            if (block.Kind == BlockKind.Image)
            {
                Picture(block.Image);
                continue;
            }

            // Runs are compared as they would be merged: where one look ends and the next begins.
            Runs(block.Inlines);
            block.Table?.Describe(sb, Runs);
            sb.Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}
