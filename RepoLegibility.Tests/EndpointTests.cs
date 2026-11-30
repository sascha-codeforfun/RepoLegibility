using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>The web addresses Facts lists: places the code could connect to, not the names XML is written with.</summary>
public static class EndpointTests
{
    [Test]
    public static void NamespacesAreNamesNotAddresses()
    {
        const string source = """
            using System.Text;
            namespace App;
            public static class Metadata
            {
                public static string Write()
                {
                    var sb = new StringBuilder();
                    sb.Append("<rdf:Description xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\">\n");
                    sb.Append("  <pdfaSchema:namespaceURI>http://www.aiim.org/pdfua/ns/id/</pdfaSchema:namespaceURI>\n");
                    sb.Append("  <namespaceURI> http://ns.example/plain/ </namespaceURI>\n");
                    sb.Append("  <homepage>https://real.example/start</homepage>\n");
                    return sb.ToString();
                }
            }
            """;
        var report = Fixture.Scan(("Metadata.cs", source));
        Assert.Equal("https://real.example/start", string.Join(", ", report.Endpoints.Select(e => e.Url)), "addresses listed");
    }

    [Test]
    public static void TheSameHoldsInConfigurationFiles()
    {
        const string xml = """
            <schema>
              <namespaceURI>http://www.aiim.org/pdfa/ns/id/</namespaceURI>
              <service>https://api.real.example/v1</service>
            </schema>
            """;
        var report = Fixture.ScanFiles(("App/App.csproj", Fixture.Project),
            ("App/Program.cs", "namespace App; public static class P { public static void Main() { } }"), ("App/schema.xml", xml));
        Assert.Equal("https://api.real.example/v1", string.Join(", ", report.Endpoints.Select(e => e.Url)), "addresses listed");
    }
}
