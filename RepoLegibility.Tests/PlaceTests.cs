using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>
/// What a finding says about where: the place a file is read or written, as far as the source shows it,
/// and no further. Each case is a statement the scan once got wrong or left out.
/// </summary>
public static class PlaceTests
{
    private const string Saving = """
        using System; using System.IO; using Microsoft.Win32;
        namespace App;
        public static class Store
        {
            public static void Save(string text, string path)
            {
                string full = Path.GetFullPath(path), temp = full + ".partial";
                try
                {
                    File.WriteAllBytes(temp, new byte[1]);
                    File.Move(temp, full, overwrite: true);
                }
                catch (IOException)
                {
                    File.Delete(temp);
                }
            }
            public static void Settings(string dir) => File.WriteAllText(Path.Combine(dir, "settings.json"), "x");
        }
        public static class Program
        {
            public static void Main()
            {
                var dialog = new SaveFileDialog();
                if (dialog.ShowDialog() == true) Store.Save("hello", dialog.FileName);
                Store.Settings(AppContext.BaseDirectory);
            }
        }
        """;

    [Test]
    public static void WhatAHelperAddsToThePathStaysPartOfThePlace()
    {
        var report = Fixture.Scan(("Store.cs", Saving));
        var settings = report.Findings.Single(f => f.Line == Fixture.LineOf(Saving, "settings.json"));
        Assert.Equal("exe folder › settings.json", settings.Target, "the settings file");
        Assert.Equal(Scope.App, settings.Scope, "its scope");
    }

    [Test]
    public static void ATemporaryFileBesideThePickedOneIsNamedAsThat()
    {
        var report = Fixture.Scan(("Store.cs", Saving));
        Finding At(string code) => report.Findings.Single(f => f.Line == Fixture.LineOf(Saving, code) && f.Call.StartsWith("File.", StringComparison.Ordinal));
        Assert.Equal("a file or folder the user picks + .partial", At("File.WriteAllBytes").Target, "what is written first");
        Assert.Equal("a file or folder the user picks", At("File.Move").Target, "where it is moved to");
        var delete = At("File.Delete");
        Assert.Equal(FindingKind.FileDelete, delete.Kind, "the delete");
        Assert.Equal("a file or folder the user picks + .partial", delete.Target, "what is deleted");
        Assert.Contains(".partial", delete.Summary, "the summary of the delete");
    }

    [Test]
    public static void ASaveWithABlockBodyIsReportedWhereItWrites()
    {
        var report = Fixture.Scan(("Store.cs", Saving));
        Assert.Empty(report.Findings.Where(f => f.Call is "Save"), "findings at the call of the repo's own Save");
    }

    [Test]
    public static void ASaveTheScanSeesNoWriteInStaysReportedAtTheCall()
    {
        const string source = """
            using System;
            namespace App;
            public sealed class Remote
            {
                public void Save(string name)
                {
                    Console.WriteLine(name);
                }
            }
            public static class Program
            {
                public static void Main()
                {
                    var remote = new Remote();
                    remote.Save("gone.txt");
                }
            }
            """;
        var report = Fixture.Scan(("Remote.cs", source));
        var save = report.One(FindingKind.FileWrite, "gone.txt");
        Assert.Equal(Fixture.LineOf(source, "remote.Save"), save.Line, "line of the call");
    }

    [Test]
    public static void AHelperCalledWithItsOwnMemberFallsBackToTheOtherCalls()
    {
        // Reload hands Load the path Load itself stored: that call says nothing new, the first one does.
        const string source = """
            using System; using System.IO;
            namespace App;
            public sealed class Model
            {
                public string FilePath { get; private set; } = "";
                public void Load(string configPath) { FilePath = configPath; }
                public void Reload() { Load(FilePath); }
                public void Keep() { Store.Write(FilePath); }
            }
            public static class Store
            {
                public static void Write(string path)
                {
                    var temp = path + ".tmp";
                    File.WriteAllText(temp, "x");
                }
            }
            public static class Program
            {
                public static void Main()
                {
                    var model = new Model();
                    model.Load(Path.Combine(AppContext.BaseDirectory, "app.json"));
                    model.Reload();
                    model.Keep();
                }
            }
            """;
        var report = Fixture.Scan(("Model.cs", source));
        var write = report.One(FindingKind.FileWrite, "WriteAllText");
        Assert.Equal("exe folder › app.json + .tmp", write.Target, "where it writes");
    }

    private const string FontFolders = """
        using System; using System.Collections.Generic; using System.IO; using System.Linq;
        namespace App;
        public static class Fonts
        {
            private static IEnumerable<string> SystemFolders()
            {
                if (OperatingSystem.IsWindows())
                {
                    yield return Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                    yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
                    yield break;
                }
                yield return "/usr/share/fonts";
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                yield return Path.Combine(home, ".local", "share", "fonts");
                yield return Path.Combine(home, ".fonts");
            }
            public static void Main()
            {
                foreach (var folder in SystemFolders())
                {
                    var paths = Directory.EnumerateFiles(folder, "*").Where(p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".otf")).ToList();
                    foreach (var path in paths) File.ReadAllBytes(path);
                }
            }
        }
        """;

    [Test]
    public static void SeveralFoldersAreSeveralPlacesNotOnePath()
    {
        var report = Fixture.Scan(("Fonts.cs", FontFolders));
        var listing = report.One(FindingKind.FolderListing, "EnumerateFiles");
        Assert.Equal("5 places: Windows fonts folder; user's AppData (Local) › Microsoft › Windows › Fonts; /usr/share/fonts; …", listing.Target, "the folders listed");
        Assert.Equal(Legibility.Clear, listing.Legibility, "how well the listing is traced");
    }

    [Test]
    public static void WhatANameIsTestedAgainstIsAFilterNotAFolder()
    {
        var report = Fixture.Scan(("Fonts.cs", FontFolders));
        var read = report.One(FindingKind.FileRead, "ReadAllBytes");
        Assert.Contains("matching *.ttf or *.otf", read.Target, "the files read");
        Assert.Lacks("› .ttf", read.Target, "the files read");
        Assert.Lacks("› .otf", read.Target, "the files read");
    }

    private const string Names = """
        using System; using System.IO;
        namespace App;
        public sealed class Archive
        {
            public string Folder { get; set; }
            public void Baseline() => File.WriteAllText(Path.Combine(Folder, "baseline.txt"), "x");
            public void Dead(string folder) => File.WriteAllText(Path.Combine(folder, "dns.json"), "x");
        }
        public static class Names
        {
            private static readonly string[] Notices = { "THIRD-PARTY-NOTICES.txt", "MIT.txt", "MPL-1.1.txt", "Apache-2.0.txt", "OFL.txt" };
            public static void Restore()
            {
                foreach (var notice in Notices)
                    File.Create(Path.Combine(AppContext.BaseDirectory, "licenses", notice));
            }
            private static readonly (string File, string Sha)[] Kit = [("a.txt", "11"), ("b.txt", "22")];
            public static void Check()
            {
                foreach (var (file, sha) in Kit)
                    File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file));
            }
            private static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
            public static void Beside()
            {
                string path = Path.Combine(Path.GetTempPath(), "other.txt");
                File.Delete(path);
                File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "data.txt"));
            }
            public static void Main() { Restore(); Check(); Beside(); new Archive().Baseline(); }
        }
        """;

    [Test]
    public static void AFolderSetAtRunTimeStaysInFrontOfTheFileName()
    {
        var report = Fixture.Scan(("Names.cs", Names));
        var write = report.Findings.Single(f => f.Line == Fixture.LineOf(Names, "baseline.txt"));
        Assert.Equal("a value set at run time (Folder) › baseline.txt", write.Target, "where it writes");
        Assert.Equal(Legibility.PartlyClear, write.Legibility, "how well it is traced");
    }

    [Test]
    public static void AFileNameAloneIsNotAPlaceWhenTheFolderWasNeverFound()
    {
        var report = Fixture.Scan(("Names.cs", Names));
        var write = report.Findings.Single(f => f.Line == Fixture.LineOf(Names, "dns.json"));
        Assert.Equal(Legibility.Untraced, write.Legibility, "how well it is traced");
        Assert.Equal(Finding.NotTraced, write.Target, "where it writes");
        Assert.Contains("parameter folder of Dead", string.Join(" / ", write.Reasons), "why");
    }

    [Test]
    public static void NamesFromAListAreOneOfThemInTheirPlaceInThePath()
    {
        var report = Fixture.Scan(("Names.cs", Names));
        var create = report.Findings.Single(f => f.Line == Fixture.LineOf(Names, "File.Create"));
        Assert.Equal("exe folder › licenses › THIRD-PARTY-NOTICES.txt, MIT.txt or 3 more", create.Target, "the notices");
    }

    [Test]
    public static void ALoopThatTakesEachRowApartReadsTheTable()
    {
        var report = Fixture.Scan(("Names.cs", Names));
        var read = report.Findings.Single(f => f.Line == Fixture.LineOf(Names, "File.ReadAllBytes"));
        Assert.Equal("exe folder › a.txt or b.txt", read.Target, "the files read");
        Assert.Equal(Legibility.Clear, read.Legibility, "how well it is traced");
    }

    [Test]
    public static void APathTheCompilerFillsInIsTheSourceFilesOwn()
    {
        // Here() returns its [CallerFilePath] parameter, named path. Beside has a variable named path as well,
        // in the temp folder; that one has nothing to do with it.
        var report = Fixture.Scan(("Names.cs", Names));
        var read = report.Findings.Single(f => f.Line == Fixture.LineOf(Names, "data.txt"));
        Assert.Equal("where its source file was when it was built › data.txt", read.Target, "the file read");
        Assert.Lacks("temp folder", read.Target, "the file read");
        Assert.Equal(Legibility.Clear, read.Legibility, "how well it is traced");
    }

    [Test]
    public static void AMemberNamedLocationOnTheReposOwnTypeIsThatMember()
    {
        const string source = """
            using System; using System.Collections.Generic; using System.IO;
            namespace App;
            public sealed class Lib
            {
                private sealed record FontFile(string Family, bool Bold, string Location);
                private readonly List<FontFile> files;
                public Lib() { files = Scan(Environment.GetFolderPath(Environment.SpecialFolder.Fonts)); }
                private static List<FontFile> Scan(string folder)
                {
                    var found = new List<FontFile>();
                    foreach (var path in Directory.EnumerateFiles(folder, "*"))
                        found.Add(new FontFile("x", false, path));
                    return found;
                }
                public byte[] Face()
                {
                    foreach (var file in files) return Load(file.Location);
                    return Array.Empty<byte>();
                }
                public static byte[] Load(string path) => File.ReadAllBytes(path);
            }
            public static class Program { public static void Main() { new Lib().Face(); } }
            """;
        var report = Fixture.Scan(("Lib.cs", source));
        var read = report.One(FindingKind.FileRead, "ReadAllBytes");
        Assert.Equal(Legibility.PartlyClear, read.Legibility, "how well the read is traced");
        Assert.Contains("files found at run time in Windows fonts folder", read.Target, "the files read");
    }

    [Test]
    public static void AMemberWrittenAsOneExpressionKeepsItsOwnParameter()
    {
        // NewRequest(string url) => … has no block. Page, further up, has a variable named url too; the request for
        // robots.txt must not be traced into it.
        const string source = """
            using System; using System.Net.Http; using System.Threading.Tasks;
            namespace App;
            public sealed class Session
            {
                private readonly HttpClient client = new();
                public async Task<string> Page(string target)
                {
                    string url = "https://pages.example/" + target;
                    using var request = NewRequest(url);
                    using var response = await client.SendAsync(request);
                    return "";
                }
                internal async Task<double?> Robots(string websiteUrl)
                {
                    var robots = new Uri(new Uri(websiteUrl), "/robots.txt");
                    using var again = NewRequest(robots.AbsoluteUri);
                    using var answer = await client.SendAsync(again).ConfigureAwait(false);
                    return null;
                }
                private HttpRequestMessage NewRequest(string url) => new(HttpMethod.Get, url);
            }
            public static class Program { public static async Task Main(string[] args) { var s = new Session(); await s.Page(args[0]); await s.Robots(args[1]); } }
            """;
        var report = Fixture.Scan(("Session.cs", source));
        var robots = report.Findings.Single(f => f.Kind == FindingKind.Network && f.Line == Fixture.LineOf(source, "SendAsync(again)"));
        Assert.Contains("/robots.txt", robots.Target, "the robots request");
        Assert.Lacks("pages.example", robots.Target, "the robots request");
        Assert.Empty(robots.Trace.Where(s => s.Code.Contains("pages.example", StringComparison.Ordinal)), "steps of the robots request that belong to Page");
    }

    [Test]
    public static void AHelperThatAddsToThePathIsNotSaidToPassItStraightOn()
    {
        var report = Fixture.Scan(("Store.cs", Saving));
        Finding At(string code) => report.Findings.Single(f => f.Line == Fixture.LineOf(Saving, code) && f.Call.StartsWith("File.", StringComparison.Ordinal));
        var write = string.Join(" / ", At("File.WriteAllBytes").Notes.Concat(At("File.WriteAllBytes").Calls.SelectMany(c => c.Via)));
        Assert.Contains("Save adds to the value and passes it on", write, "the note on the write");
        Assert.Contains("which adds to its parameter path", write, "the call of the write");
        Assert.Lacks("straight on", write, "the note on the write");
        var move = string.Join(" / ", At("File.Move").Notes);
        Assert.Contains("Save passes the value straight on", move, "the note on the move");
    }

    [Test]
    public static void SomethingNotFixedBetweenTwoTextsIsMarked()
    {
        const string source = """
            using System; using System.IO;
            namespace App;
            public static class Program
            {
                public static void Main()
                {
                    var zip = Path.Combine(Path.GetTempPath(), "scan-" + Guid.NewGuid().ToString("N") + ".zip");
                    File.Delete(zip);
                    var log = Path.Combine(Path.GetTempPath(), "scan" + ".log");
                    File.Delete(log);
                }
            }
            """;
        var report = Fixture.Scan(("Program.cs", source));
        Assert.Equal("temp folder › scan- + … + .zip", report.Findings.Single(f => f.Line == Fixture.LineOf(source, "File.Delete(zip)")).Target, "the name with a part made at run time");
        Assert.Lacks("…", report.Findings.Single(f => f.Line == Fixture.LineOf(source, "File.Delete(log)")).Target, "the name with nothing in between");
    }

    [Test]
    public static void TheOverviewNamesSeveralPlacesInItsOwnWords()
    {
        var report = Fixture.Scan(("Fonts.cs", FontFolders));
        var line = AiExport.Build(report).Replace("\r\n", "\n").Split('\n').Single(l => l.StartsWith("- Files, all users and computer settings", StringComparison.Ordinal));
        Assert.Lacks("places:", line, "the Overview's line");
        Assert.Contains("/usr/share/fonts, Windows fonts folder, user's AppData (Local) › Microsoft › Windows › Fonts and 2 more", line, "the Overview's line");
    }

    [Test]
    public static void OnePlaceIsOnePlace()
    {
        var report = Fixture.Scan(("Store.cs", """
            using System.IO;
            namespace App;
            public static class Program
            {
                public static void Main() { File.WriteAllText("out.txt", "x"); }
            }
            """));
        Assert.Equal(1, report.Writes, "passages that write");
        Assert.Contains("1 code passage writes or deletes, to 1 distinct place\n", AiExport.Build(report).Replace("\r\n", "\n"), "the summary line");
    }
}
