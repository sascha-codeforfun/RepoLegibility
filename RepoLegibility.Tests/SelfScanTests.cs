using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>
/// Four things the scan got wrong about its own source, each rebuilt here in a made-up repo: a member
/// that shares a class's name, a loop variable whose type the loop doesn't spell out, the repo's own
/// Save method reported at the call as well as inside, and a marker of generated code quoted in a string.
/// </summary>
public static class SelfScanTests
{
    [Test]
    public static void AMemberNamedLikeAClassIsNotThatClass()
    {
        const string source = """
            using System.Collections.Generic;
            namespace App;
            public sealed record Hit(string File, int Line);
            public static class Names
            {
                public static string Tidy(Hit f) => f.File.Replace('\\', '/');
                public static string First(List<Hit> hits) => hits[0].File.Replace("a", "b");
                public static void Main() { }
            }
            """;
        var report = Fixture.Scan(("Names.cs", source));
        Assert.Empty(report.Findings.Where(f => f.Call.Contains("Replace", StringComparison.Ordinal)), "findings for text replaced in a member named File");
    }

    [Test]
    public static void TheClassItselfIsStillFound()
    {
        const string source = """
            namespace App;
            public static class Swap
            {
                public static void Plain() => File.Replace("new.txt", "old.txt", null);
                public static void Full() => System.IO.File.Replace("new2.txt", "old2.txt", null);
                public static void Main() { Plain(); Full(); }
            }
            """;
        var report = Fixture.Scan(("Swap.cs", source));
        var lines = report.Findings.Where(f => f.Call.Contains("File.Replace", StringComparison.Ordinal)).Select(f => f.Line).OrderBy(l => l).ToList();
        Assert.Equal($"{Fixture.LineOf(source, "Plain() =>")}, {Fixture.LineOf(source, "Full() =>")}", string.Join(", ", lines), "lines with File.Replace");
    }

    [Test]
    public static void ALoopVariableTakesTheTypeOfWhatItLoopsOver()
    {
        // Two types have a Path. The loop runs over a list of FontFile, so file.Path is FontFile's, filled
        // from the files a folder holds; taking Face2's by name ended in "the source doesn't say".
        const string source = """
            using System; using System.Collections.Generic; using System.IO; using System.Text;
            namespace App;
            public sealed class Lib
            {
                private sealed record FontFile(string Family, bool Bold, string Path);
                private readonly List<FontFile> files;
                public Lib() { files = Scan(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) }); }
                private static List<FontFile> Scan(IEnumerable<string> folders)
                {
                    var found = new List<FontFile>();
                    foreach (var folder in folders)
                        foreach (var path in Directory.EnumerateFiles(folder, "*"))
                            found.Add(new FontFile("x", false, path));
                    return found;
                }
                public byte[] Face()
                {
                    foreach (var file in files) return Load(file.Path);
                    return Array.Empty<byte>();
                }
                public static byte[] Load(string path) => File.ReadAllBytes(path);
            }
            public static class Program { public static void Main() { new Lib().Face(); } }
            public sealed class Face2
            {
                public string Path { get; }
                public string Family { get; }
                public Face2(string path, byte[] data) { Path = path; Family = Encoding.BigEndianUnicode.GetString(data); }
            }
            """;
        var report = Fixture.Scan(("Lib.cs", source));
        var read = report.One(FindingKind.FileRead, "ReadAllBytes");
        Assert.Equal(Legibility.PartlyClear, read.Legibility, "how well the font read is traced");
        Assert.Contains("found in a folder", string.Join(" / ", read.Reasons), "why");
    }

    [Test]
    public static void TheReposOwnSaveIsReportedOnceWhereItWrites()
    {
        const string source = """
            using System.IO;
            namespace App;
            public static class Store
            {
                public static void Save(string text, string path) => File.WriteAllText(path, text);
            }
            public static class Program
            {
                public static void Main() { Store.Save("hello", "out.txt"); }
            }
            """;
        var report = Fixture.Scan(("Store.cs", source));
        var writes = report.Of(FindingKind.FileWrite);
        Assert.Equal(1, writes.Count, "writes reported");
        Assert.Equal(Fixture.LineOf(source, "File.WriteAllText"), writes[0].Line, "line of the write");
    }

    [Test]
    public static void ASaveTheRepoDoesNotDeclareIsStillReported()
    {
        const string source = """
            namespace App;
            public static class Program
            {
                public static void Main()
                {
                    var document = new System.Xml.XmlDocument();
                    document.Save("settings.xml");
                }
            }
            """;
        var report = Fixture.Scan(("Program.cs", source));
        var write = report.One(FindingKind.FileWrite, "Save");
        Assert.Equal(Fixture.LineOf(source, "document.Save"), write.Line, "line of the write");
    }

    [Test]
    public static void GeneratedCodeIsMarkedInACommentNotInAString()
    {
        const string quoting = """
            namespace App;
            public static class Rules
            {
                public const string Marker = "<auto-generated";
                public static void Main() { }
            }
            """;
        const string generated = """
            // <auto-generated>
            //   This file was written by a tool.
            // </auto-generated>
            namespace App;
            public static class Made
            {
                public static int One() => 1;
            }
            """;
        var report = Fixture.Scan(("Rules.cs", quoting), ("Made.g.cs", generated), ("Other.cs", generated.Replace("Made", "Other")));
        Assert.Equal(2, report.Metrics.GeneratedFiles, "files counted as generated");
    }
}
