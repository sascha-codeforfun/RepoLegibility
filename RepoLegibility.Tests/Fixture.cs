using System.IO.Compression;
using System.Text;
using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>
/// A repo made up for one test: its files are zipped into the temp folder, scanned the way the app
/// scans a dropped zip, and the zip is deleted again. Nothing in it is built or run.
/// </summary>
public static class Fixture
{
    /// <summary>A project file like the ones the scanned repos have: an exe, no packages.</summary>
    public const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
        </Project>
        """;

    /// <summary>Scans a repo of one project, App/App.csproj, holding the given C# files (name, source).</summary>
    public static ScanReport Scan(params (string Name, string Source)[] files) =>
        ScanFiles([("App/App.csproj", Project), .. files.Select(f => ("App/" + f.Name, f.Source))]);

    /// <summary>Scans a repo made of exactly these files (path inside the repo, text).</summary>
    public static ScanReport ScanFiles(params (string Path, string Text)[] files)
    {
        var zip = Path.Combine(Path.GetTempPath(), "repolegibility-test-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (var (path, text) in files)
                {
                    using var stream = archive.CreateEntry("fixture/" + path).Open();
                    stream.Write(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")));
                }
            }
            return Analyzer.Analyze(zip, "test");
        }
        finally
        {
            File.Delete(zip);
        }
    }

    /// <summary>The 1-based line of the first line of the source that contains the text.</summary>
    public static int LineOf(string source, string text)
    {
        var lines = source.Replace("\r\n", "\n").Split('\n');
        int i = Array.FindIndex(lines, l => l.Contains(text, StringComparison.Ordinal));
        if (i < 0) throw new AssertionException($"«{text}» isn't in the fixture");
        return i + 1;
    }

    public static List<Finding> Of(this ScanReport report, FindingKind kind) => report.Findings.Where(f => f.Kind == kind).ToList();

    /// <summary>The one finding of a kind whose target, call or summary contains the text.</summary>
    public static Finding One(this ScanReport report, FindingKind kind, string text)
    {
        var found = report.Of(kind).Where(f => (f.Target + "|" + f.Call + "|" + f.Summary).Contains(text, StringComparison.Ordinal)).ToList();
        if (found.Count != 1)
            throw new AssertionException($"expected one {kind} finding with «{text}», got {found.Count}:\n  " +
                                         string.Join("\n  ", report.Of(kind).Select(f => $"{f.File}:{f.Line} {f.Call} | {f.Target} | {f.Summary}")));
        return found[0];
    }
}
