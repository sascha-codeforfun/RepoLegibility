using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AccessibleDocWriter.Core.Fonts;
using RepoLegibility.Core;
using RepoLegibility.Core.Report;

namespace RepoLegibility.Tests;

/// <summary>
/// The PDF report: that it is the tagged, archivable file it says it is. These tests read the file's
/// own bytes; a checker such as PAC or veraPDF is still the judge of PDF/UA and PDF/A.
/// </summary>
public static class ReportPdfTests
{
    /// <summary>A small repo with one of every kind of part the report has: cards with code, a table of clear findings, links, lists.</summary>
    private const string Rich = """
        using System;
        using System.Diagnostics;
        using System.IO;
        using System.Net.Http;
        using System.Reflection;
        using System.Runtime.CompilerServices;
        using System.Runtime.InteropServices;
        using System.Text;
        namespace App;
        public static class Worker
        {
            private static readonly HttpClient Http = new();
            [DllImport("kernel32.dll")] private static extern bool Beep(int frequency, int duration);

            public static void Run(string[] args)
            {
                // 日本語のコメント: characters a Latin font doesn't draw, and a	tab.
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "settings.json"), "{}");
                var host = Encoding.UTF8.GetString(Convert.FromBase64String("aHR0cHM6Ly9ldmlsLmV4YW1wbGU="));
                _ = Http.PostAsync(host, new StringContent(Environment.UserName));
                Process.Start("cmd.exe", "/c " + args[0]);
                var loaded = Assembly.Load(File.ReadAllBytes(Path.Combine(Path.GetTempPath(), "p.bin")));
                Beep(440, 100);
                var veryLongName = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            }

            public static string Cast(object o) => Unsafe.As<string>(o);
            public static object Attach(IntPtr unknown) => Marshal.GetObjectForIUnknown(unknown);
            public static void Schedule(object o) { ((ITaskService)o).Connect(); ((IHelper)o).Go(); }
        }

        [ComImport, Guid("2FABA4C7-4DA9-4013-9697-20CC3FD40F85")]
        internal interface ITaskService { void Connect(); }

        [ComImport, Guid("DEADBEEF-0000-4000-8000-000000000000")]
        internal interface IHelper { void Go(); }
        """;

    private static ScanReport Scan() => Fixture.Scan(("Worker.cs", Rich));

    private static string Build(ScanReport report) => Encoding.Latin1.GetString(ReportPdf.Build(report, FontLibrary.System).Pdf);

    private static List<string> Pages(string pdf)
    {
        var streams = new List<string>();
        foreach (Match m in Regex.Matches(pdf, @"<< /Length (\d+) /Filter /FlateDecode >>\nstream\n"))
        {
            int start = m.Index + m.Length, length = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            using var packed = new MemoryStream(Encoding.Latin1.GetBytes(pdf.Substring(start, length)));
            using var unpacked = new MemoryStream();
            using (var z = new ZLibStream(packed, CompressionMode.Decompress)) z.CopyTo(unpacked);
            string text = Encoding.Latin1.GetString(unpacked.ToArray());
            if (text.Contains(" Tf\n", StringComparison.Ordinal)) streams.Add(text);
        }
        return streams;
    }

    private sealed record Element(int Number, string Type, int Parent, string Kids, string Line);

    /// <summary>The structure elements, in the order they are read.</summary>
    private static List<Element> Structure(string pdf) =>
        Regex.Matches(pdf, @"(\d+) 0 obj\n(<< /Type /StructElem /S /(\w+) /P (\d+) 0 R[^\n]*?/K \[([^\]]*)\][^\n]*)")
            .Select(m => new Element(int.Parse(m.Groups[1].Value), m.Groups[3].Value, int.Parse(m.Groups[4].Value), m.Groups[5].Value, m.Groups[2].Value)).ToList();

    private static int CountOf(string whole, string part) => Regex.Matches(whole, Regex.Escape(part)).Count;

    [Test]
    public static void TheFileCarriesBothConformanceMarksAndWhatTheyRequire()
    {
        string pdf = Build(Scan());
        Assert.True(pdf.StartsWith("%PDF-1.7\n%", StringComparison.Ordinal), "header");
        Assert.Contains("<pdfuaid:part>1</pdfuaid:part>", pdf);
        Assert.Contains("<pdfaid:part>2</pdfaid:part>", pdf);
        Assert.Contains("<pdfaid:conformance>A</pdfaid:conformance>", pdf);
        Assert.Contains("/MarkInfo << /Marked true >>", pdf);
        Assert.Contains("/Lang (en-US)", pdf);
        Assert.Contains("/ViewerPreferences << /DisplayDocTitle true >>", pdf);
        Assert.Contains("/Type /StructTreeRoot", pdf);
        Assert.Contains("/S /GTS_PDFA1", pdf);
        Assert.Contains("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">RepoLegibility report: fixture", pdf);
        Assert.Lacks("/Encrypt", pdf);
        Assert.True(pdf.EndsWith("%%EOF\n", StringComparison.Ordinal), "end of file");
    }

    [Test]
    public static void TheSameScanGivesTheSameBytes()
    {
        var report = Scan();
        Assert.True(Build(report) == Build(report), "two reports of one scan are the same file");
    }

    [Test]
    public static void EverythingDrawnIsTaggedOrAnArtifact()
    {
        var pages = Pages(Build(Scan()));
        Assert.True(pages.Count >= 3, "the report runs over several pages");
        foreach (var page in pages)
        {
            int depth = 0, tagged = 0;
            foreach (var line in page.Split('\n'))
            {
                if (line.EndsWith(" BDC", StringComparison.Ordinal) || line.EndsWith(" BMC", StringComparison.Ordinal))
                {
                    depth++;
                    tagged += line.Contains("/MCID", StringComparison.Ordinal) ? 1 : 0;
                }
                else if (line == "EMC") depth--;
                else if (line.EndsWith(" TJ", StringComparison.Ordinal) || line.EndsWith(" Do", StringComparison.Ordinal) || line == "f")
                    Assert.True(depth > 0, "painted outside marked content: " + line);
            }
            Assert.Equal(0, depth, "marked content is balanced");
            Assert.True(tagged > 0, "a page has tagged content");
            Assert.Contains("/Artifact << /Type /Pagination /Subtype /Footer >> BDC", page, "the footer is decoration");
            Assert.Lacks("/Subtype /Layout", page, "only the kinds of artifact PDF knows");
        }
    }

    [Test]
    public static void NoStructureElementIsEmptyAndEveryTypeIsAStandardOne()
    {
        string pdf = Build(Scan());
        Assert.Lacks("/K []", pdf, "an element without content would be an empty tag");
        var standard = new HashSet<string> { "Document", "H1", "H2", "H3", "H4", "P", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD", "Link" };
        var types = Regex.Matches(pdf, @"/Type /StructElem /S /(\w+)").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Empty(types.Where(t => !standard.Contains(t)), "types that would need a role map");
        foreach (var type in new[] { "Document", "H1", "H2", "H3", "P", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD", "Link" })
            Assert.True(types.Contains(type), "the report has a " + type);
    }

    [Test]
    public static void HeadingsStartAtOneAndNeverSkipALevel()
    {
        var levels = Structure(Build(Scan())).Where(e => Regex.IsMatch(e.Type, @"^H\d$")).Select(e => e.Type[1] - '0').ToList();
        Assert.Equal(1, levels[0], "the first heading");
        Assert.Equal(1, levels.Count(l => l == 1), "one title");
        for (int i = 1; i < levels.Count; i++)
            Assert.True(levels[i] <= levels[i - 1] + 1, $"heading {i}: H{levels[i]} after H{levels[i - 1]}");
    }

    [Test]
    public static void TablesAreRegularAndTheirHeaderCellsSayWhatTheyName()
    {
        string pdf = Build(Scan());
        var all = Structure(pdf);
        var byNumber = all.ToDictionary(e => e.Number);
        List<Element> Kids(Element e) => Regex.Matches(e.Kids, @"(\d+) 0 R").Select(m => int.Parse(m.Groups[1].Value)).Where(byNumber.ContainsKey).Select(n => byNumber[n]).ToList();

        var tables = all.Where(e => e.Type == "Table").ToList();
        Assert.True(tables.Count >= 3, "tables");
        foreach (var table in tables)
        {
            var rows = Kids(table);
            Assert.Empty(rows.Where(r => r.Type != "TR").Select(r => r.Type), "a table's children that aren't rows");
            var widths = rows.Select(r => Kids(r).Count(c => c.Type is "TH" or "TD")).Distinct().ToList();
            Assert.Equal(1, widths.Count, "every row of a table has the same number of cells");
        }
        foreach (var th in all.Where(e => e.Type == "TH"))
            Assert.True(Regex.IsMatch(th.Line, @"/A << /O /Table /Scope /(Column|Row) >>"), "a header cell names its column or its row");

        // The table of clear findings: four columns named once, however many pages it runs over.
        var clear = tables.Single(t => Kids(Kids(t)[0]).All(c => c.Line.Contains("/Scope /Column", StringComparison.Ordinal)));
        Assert.Equal(4, Kids(Kids(clear)[0]).Count, "columns");
    }

    [Test]
    public static void LinksAreAnnotationsTiedToTheirElementWithWordsOfTheirOwn()
    {
        string pdf = Build(Scan());
        int links = CountOf(pdf, "/Subtype /Link");
        Assert.True(links >= 10, "the contents lead to the sections");
        Assert.Equal(links, CountOf(pdf, "/Type /OBJR"), "every link has its element");
        Assert.Equal(links, CountOf(pdf, "/StructParent "), "and its element has it");
        Assert.Equal(links, Regex.Matches(pdf, @"/Subtype /Link[^\n]*/Contents \([^)]").Count, "every link says what it is");
        Assert.Equal(links, Regex.Matches(pdf, @"/Subtype /Link[^\n]*/Dest \[").Count, "every link leads to a place in the file");
        Assert.Contains("/Contents (Section: Summary)", pdf);
        Assert.Contains("/Tabs /S", pdf);
        Assert.True(Structure(pdf).Count(e => e.Type == "Link") <= links, "a link that wraps is one element");
    }

    [Test]
    public static void TheBookmarksNameEverySectionAndFinding()
    {
        var report = Scan();
        string pdf = Build(report);
        Assert.Contains("/Type /Outlines", pdf);
        foreach (var title in new[] { "Contents", "In plain words", "Summary", "Facts" })
            Assert.Contains("/Title (" + title + ")", pdf, "bookmark");
        // No place to sign: a report that goes through a digital workflow is signed off there.
        Assert.Lacks("/Title (Review)", pdf, "the review section");
        var card = report.Counted.First(f => f.Legibility == Legibility.Opaque);
        Assert.True(Regex.IsMatch(pdf, @"/Title \(#" + card.Id + " "), "a finding with a card is a bookmark");
    }

    [Test]
    public static void ACharacterNoFontDrawsDoesNotStopTheReport()
    {
        // Whether a font here draws Japanese depends on the machine; the report has to come out either way.
        var (pdf, saved) = ReportPdf.Build(Scan(), FontLibrary.System);
        Assert.True(pdf.Length > 10_000, "a report was written");
        Assert.True(saved.Pages >= 3, "pages");
        Assert.True(saved.Notes.All(n => n.Length > 0), "notes are sentences");
    }

    [Test]
    public static void AVeryLongLineAndManyFindingsStillLayOut()
    {
        var methods = string.Concat(Enumerable.Range(0, 400).Select(i => $"    public static void M{i}() => System.IO.File.WriteAllText(\"out{i}.txt\", \"x\");\n"));
        var report = Fixture.Scan(("Many.cs", "namespace App;\npublic static class Many\n{\n" + methods + "}\n"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (bytes, saved) = ReportPdf.Build(report, FontLibrary.System);
        Assert.True(clock.Elapsed.TotalSeconds < 30, $"took {clock.Elapsed.TotalSeconds:0.0} s");
        Assert.True(saved.Pages >= 8, "400 clear findings run over many pages: " + saved.Pages);
        string pdf = Encoding.Latin1.GetString(bytes);
        var clear = Structure(pdf).Where(e => e.Type == "TH" && e.Line.Contains("/Scope /Column", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, clear.Count, "the header row is tagged once; on further pages it is drawn as decoration");
        Assert.Equal(400, report.Clear, "findings");
    }

    [Test]
    public static void AStoppedSaveWritesNothingAndLeavesAnExistingFileAlone()
    {
        string folder = Path.Combine(Path.GetTempPath(), "repolegibility-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "report.pdf");
            File.WriteAllText(path, "the old file");
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            bool stopped = false;
            try { ReportPdf.Save(Scan(), path, FontLibrary.System, null, cancel.Token); }
            catch (OperationCanceledException) { stopped = true; }
            Assert.True(stopped, "the save stops");
            Assert.Equal("the old file", File.ReadAllText(path), "the existing file");
            Assert.Equal(1, Directory.GetFiles(folder).Length, "nothing left beside it");

            var saved = ReportPdf.Save(Scan(), path, FontLibrary.System);
            Assert.True(File.ReadAllBytes(path).AsSpan(0, 5).SequenceEqual("%PDF-"u8), "the report replaced it");
            Assert.Equal(1, Directory.GetFiles(folder).Length, "no partial file left behind");
            Assert.True(saved.Pages > 0, "pages");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public static void TheSuggestedNameIsAFileName()
    {
        var name = ReportPdf.SuggestedName(Scan());
        Assert.True(name.EndsWith(".pdf", StringComparison.Ordinal) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, name);
    }

    // ---- the copied PDF code ---------------------------------------------------------------------

    /// <summary>
    /// The PDF writer, the fonts and the page model in RepoLegibility.Core/PdfKit are AccessibleDocWriter's
    /// (1.1.0, commit f034f29), copied unchanged. This list is what "unchanged" means: a file edited here
    /// fails the test, so a fix goes into AccessibleDocWriter and comes back as a fresh copy with new hashes.
    /// </summary>
    private static readonly (string File, string Sha256)[] Kit =
    [
        ("Fonts/FontFace.cs", "734f2655d863dc20fe244a8a78204961f897e4b26ac0345b998837fc2885edbc"),
        ("Fonts/FontLibrary.cs", "72d6c4d15d2081789526f0bd7670fb8d91092eee536371656ea3dadf5eb9ebb1"),
        ("Images/ImageReader.cs", "03239383491cb70a8d3dac95506299712798c1df3447048c1fc1627983eddb07"),
        ("Images/PngWriter.cs", "a3baa1ac13dfaa3d1a0b658cff13d04f1d550be5cb551f1d83aa9080ed9c53bf"),
        ("Layout/PageModel.cs", "87c315528dc3441835f855f16612c878ba14a001e7b48a1e73dc4f369c97e1d4"),
        ("Model/DocTable.cs", "36b5f9dbdb79eca7d55825a6cf7b2ed9f369ea31abebb2330a44d065d4354e06"),
        ("Model/Document.cs", "cbaa85eb649a6be0080e2a8847dbd32c465a196bed89267167485a67d4b88865"),
        ("Model/DocumentSignature.cs", "f54e7fea05e6660efdc0dc3c6a32700de4bed35d4a5f9ca462d84380edf8e7fb"),
        ("Model/StyleSheet.cs", "c9a17d7cf28cbc497240b673eac45b96182f9854f5ac1603fbf713f46fc29ef7"),
        ("Pdf/PdfContentBuilder.cs", "02088ef62f57e7c54931bf592bcb5639c7a74fdbfd41bf793f5c510653669519"),
        ("Pdf/PdfFontData.cs", "bed3b0c299c26dce6271e25f4aa1370f19a739f4b5022c58e5b162c0ee4afea9"),
        ("Pdf/PdfFormat.cs", "efd9278f950d1b7c7a7ad52196c56167360039c948dafeb7cab1760428e624f7"),
        ("Pdf/SfntTables.cs", "71fb0bcc33ad9cb386618ce95bd7da25537426db36e764d523c5b1b63ccef685"),
        ("Pdf/SrgbProfile.cs", "35445bca6d66cba17c157ad76fd4d2d6d238e4ad54894973d15b67906da49e1d"),
        ("Pdf/SvgPdf.cs", "6b70a8e2b23fd2ed51299c7edab17c6573f3d473d65526ffb6f075b7372025db"),
        ("Pdf/TaggedPdfWriter.cs", "70793738c95ba237a55f01c55a38f572ee30b4434904fce1c3e1b3ef3a107d59"),
        ("Pdf/TrueTypeFile.cs", "a5cd8bef1f0d979d4207b6828906280de00b4875d1487cab622606900e3b1dd5"),
        ("Pdf/Xmp.cs", "af49576aae6cb47e9effc42004499d380964ab69a35bb208ebc6959ef21f6c40"),
        ("Svg/SvgModel.cs", "21fdadc659c64c6efef5d276a201a389d18c774c2a4ee96c38aa737220f8e4ff"),
        ("Svg/SvgPathData.cs", "c4c4a51cec4c2802b29370b7b2d204c3936de114fa31f11f767519a0032809d5"),
        ("Svg/SvgPicture.cs", "6d4397f5aba29477ee8b76f96c1eb8c9379a2b1244348b50a1898289f98941f7"),
        ("Svg/SvgRaster.cs", "5e8b42f995188b9a62d0b05a41ea6335e0b13d50b3e777cc95eefdde6a9a4d1d"),
        ("Svg/SvgReader.cs", "a49b088df33c6e3a1f34d2ba1b788319cf5baa75d5d703dd7f5cd2cf5617cd84"),
        ("Xml/XmlGuard.cs", "f3e1496f46e969ea308c9b979ce5ee6431649c1f475a2e502c8a88271b6df1b8"),
    ];

    private static string Here([CallerFilePath] string path = "") => path;

    [Test]
    public static void TheCopiedPdfCodeIsUnchanged()
    {
        string here = Here();
        string kit = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(here)!)!, "RepoLegibility.Core", "PdfKit");
        // Run from a build without its source beside it, there is nothing to compare.
        if (!Directory.Exists(kit)) return;
        var found = Directory.GetFiles(kit, "*.cs", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(kit, f).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(string.Join(", ", Kit.Select(k => k.File)), string.Join(", ", found), "the files of the kit");
        foreach (var (file, sha) in Kit)
            Assert.Equal(sha, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(kit, file)))), file);
    }
}
