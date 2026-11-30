using System.Globalization;
using System.Security;
using System.Text;

namespace AccessibleDocWriter.Core.Pdf;

/// <summary>What a PDF says about itself, in the two places it says it: the information dictionary and the XMP packet.</summary>
internal sealed record PdfMetadata(string Title, string Author, string Description, string Keywords, string Language, string Producer, DateTimeOffset? Created);

/// <summary>
/// The XMP metadata packet. It carries the two marks checkers look for — PDF/A-2a
/// (<c>pdfaid</c>) and PDF/UA-1 (<c>pdfuaid</c>) — and the same title, author, description,
/// keywords and dates the information dictionary has, since PDF/A wants the two to agree.
/// </summary>
internal static class Xmp
{
    public static string PdfDate(DateTimeOffset when) => "D:" + when.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";

    public static string XmpDate(DateTimeOffset when) => when.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static byte[] Build(PdfMetadata meta)
    {
        static string E(string text) => SecurityElement.Escape(text) ?? string.Empty;
        var sb = new StringBuilder();
        sb.Append("<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n");
        sb.Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n");
        sb.Append(" <rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n");

        sb.Append("  <rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">\n");
        sb.Append("   <dc:format>application/pdf</dc:format>\n");
        sb.Append("   <dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(E(meta.Title)).Append("</rdf:li></rdf:Alt></dc:title>\n");
        if (meta.Author.Length > 0)
        {
            sb.Append("   <dc:creator><rdf:Seq><rdf:li>").Append(E(meta.Author)).Append("</rdf:li></rdf:Seq></dc:creator>\n");
        }

        if (meta.Description.Length > 0)
        {
            sb.Append("   <dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(E(meta.Description)).Append("</rdf:li></rdf:Alt></dc:description>\n");
        }

        sb.Append("   <dc:language><rdf:Bag><rdf:li>").Append(E(meta.Language)).Append("</rdf:li></rdf:Bag></dc:language>\n");
        sb.Append("  </rdf:Description>\n");

        sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\">\n");
        sb.Append("   <pdf:Producer>").Append(E(meta.Producer)).Append("</pdf:Producer>\n");
        if (meta.Keywords.Length > 0)
        {
            sb.Append("   <pdf:Keywords>").Append(E(meta.Keywords)).Append("</pdf:Keywords>\n");
        }

        sb.Append("  </rdf:Description>\n");

        sb.Append("  <rdf:Description rdf:about=\"\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\">\n");
        sb.Append("   <xmp:CreatorTool>").Append(E(meta.Producer)).Append("</xmp:CreatorTool>\n");
        if (meta.Created is { } created)
        {
            string date = XmpDate(created);
            sb.Append("   <xmp:CreateDate>").Append(date).Append("</xmp:CreateDate>\n");
            sb.Append("   <xmp:ModifyDate>").Append(date).Append("</xmp:ModifyDate>\n");
            sb.Append("   <xmp:MetadataDate>").Append(date).Append("</xmp:MetadataDate>\n");
        }

        sb.Append("  </rdf:Description>\n");

        sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">\n");
        sb.Append("   <pdfaid:part>2</pdfaid:part>\n   <pdfaid:conformance>A</pdfaid:conformance>\n");
        sb.Append("  </rdf:Description>\n");

        sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\">\n");
        sb.Append("   <pdfuaid:part>1</pdfuaid:part>\n");
        sb.Append("  </rdf:Description>\n");

        // PDF/A knows a fixed set of metadata schemas; any other one, here the PDF/UA mark, has to be described.
        sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdfaExtension=\"http://www.aiim.org/pdfa/ns/extension/\"")
          .Append(" xmlns:pdfaSchema=\"http://www.aiim.org/pdfa/ns/schema#\" xmlns:pdfaProperty=\"http://www.aiim.org/pdfa/ns/property#\">\n");
        sb.Append("   <pdfaExtension:schemas><rdf:Bag><rdf:li rdf:parseType=\"Resource\">\n");
        sb.Append("    <pdfaSchema:schema>PDF/UA Universal Accessibility Schema</pdfaSchema:schema>\n");
        sb.Append("    <pdfaSchema:namespaceURI>http://www.aiim.org/pdfua/ns/id/</pdfaSchema:namespaceURI>\n");
        sb.Append("    <pdfaSchema:prefix>pdfuaid</pdfaSchema:prefix>\n");
        sb.Append("    <pdfaSchema:property><rdf:Seq><rdf:li rdf:parseType=\"Resource\">\n");
        sb.Append("     <pdfaProperty:name>part</pdfaProperty:name>\n");
        sb.Append("     <pdfaProperty:valueType>Integer</pdfaProperty:valueType>\n");
        sb.Append("     <pdfaProperty:category>internal</pdfaProperty:category>\n");
        sb.Append("     <pdfaProperty:description>Indicates which part of ISO 14289 the document follows</pdfaProperty:description>\n");
        sb.Append("    </rdf:li></rdf:Seq></pdfaSchema:property>\n");
        sb.Append("   </rdf:li></rdf:Bag></pdfaExtension:schemas>\n");
        sb.Append("  </rdf:Description>\n");

        sb.Append(" </rdf:RDF>\n</x:xmpmeta>\n");
        sb.Append("<?xpacket end=\"w\"?>");
        return new UTF8Encoding(false).GetBytes(sb.ToString());
    }
}
