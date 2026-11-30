using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>
/// What the second look at another app's scan showed: a known folder pushed aside by the file a name is taken from,
/// a tuple's label taken for a member, values lost in tuples, and a setting without its default. One case each.
/// </summary>
public static class FollowUpTests
{
    private const string Staging = """
        using System; using System.IO; using System.Linq; using System.Collections.Generic; using System.Text.RegularExpressions; using System.Threading.Tasks;
        namespace App;
        public static class KnownFolders { public static string Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); }
        public static class Staging
        {
            private static readonly Regex VersionSuffix = new(@"-\d+$");
            public static string StagedName(string snapshotPath)
            {
                var name = Path.GetFileNameWithoutExtension(snapshotPath);
                var stripped = VersionSuffix.Replace(name, "");
                return (stripped.Length > 0 ? stripped : name) + ".zip";
            }
            public static string PublishName(string snapshotPath) => Path.GetFileNameWithoutExtension(StagedName(snapshotPath)) + "-pub" + ".zip";
            public static void Stage(string source, string target) { var temp = target + ".partial"; File.WriteAllBytes(temp, File.ReadAllBytes(source)); File.Move(temp, target, true); }
        }
        public sealed class AppRow { public string AppName = ""; public string? SnapshotPath; public string FolderPath = ""; public bool Pending; }
        public sealed class Standard { public string Source { get; private init; } = "built-in"; public static Standard Load() => new() { Source = "Tool.json" }; }
        public partial class MainWindow
        {
            private readonly List<AppRow> _apps = new();
            private void Fill(string root)
            {
                foreach (var zip in Directory.EnumerateFiles(root, "*.zip"))
                {
                    _apps.Add(new AppRow { SnapshotPath = zip, FolderPath = Path.GetDirectoryName(zip)! });
                }
            }
            private void StageOne(AppRow row, bool forPublishing)
            {
                var source = row.SnapshotPath!;
                var target = Path.Combine(KnownFolders.Downloads, forPublishing ? Staging.PublishName(source) : Staging.StagedName(source));
                Staging.Stage(source, target);
            }
            private void ReadAll()
            {
                var sources = _apps.Where(a => !a.Pending && a.SnapshotPath is not null).Select(a => (a.AppName, Source: a.SnapshotPath!)).ToList();
                foreach (var (name, source) in sources) File.ReadAllBytes(source);
            }
            private IEnumerable<(string Folder, DateTime LastChange)> Touched() { foreach (var a in _apps) yield return (a.FolderPath, DateTime.Now); }
            private async Task Poll(string root)
            {
                foreach (var (folder, last) in Touched().OrderBy(t => t.LastChange)) Directory.GetFiles(folder);
                var known = _apps.Select(a => (a.FolderPath, a.Pending)).ToList();
                foreach (var folder in await Task.Run(() => Changes(root, known))) Directory.GetDirectories(folder);
            }
            private static List<string> Changes(string root, List<(string FolderPath, bool Pending)> known)
            {
                var list = new List<string>();
                foreach (var (folderPath, pending) in known) if (!pending) list.Add(folderPath);
                return list;
            }
            public void Start(string[] args) { Fill(args[0]); StageOne(_apps[0], false); ReadAll(); Poll(args[0]).Wait(); }
        }
        public static class Program { public static void Main(string[] args) { new MainWindow().Start(args); } }
        """;

    private const string Watching = """
        using System; using System.IO; using System.Linq; using System.Collections.Generic; using System.Collections.Concurrent;
        namespace App;
        public sealed class Watcher
        {
            private readonly ConcurrentDictionary<string, DateTime> _touched = new(StringComparer.OrdinalIgnoreCase);
            public void MarkFolder(string appFolder, DateTime utc) =>
                _touched.AddOrUpdate(appFolder, utc, (_, old) => utc > old ? utc : old);
            public List<(string Folder, DateTime LastChange)> Touched() =>
                _touched.Select(p => (p.Key, p.Value)).ToList();
        }
        public partial class MainWindow
        {
            private Watcher? _watcher;
            private void Tick(string root)
            {
                var watcher = _watcher!;
                foreach (var dir in Directory.EnumerateDirectories(root))
                    watcher.MarkFolder(dir, DateTime.UtcNow);
                foreach (var (folder, last) in watcher.Touched().OrderBy(t => t.LastChange))
                {
                    var files = Directory.GetFiles(folder);
                }
            }
            public void Start(string[] args) { _watcher = new Watcher(); Tick(args[0]); }
        }
        public static class Program { public static void Main(string[] args) { new MainWindow().Start(args); } }
        """;

    private const string OneLine = """
        using System.IO; using System.Collections.Generic;
        namespace App;
        public sealed class Row { public string? SnapshotPath; public string FolderPath = ""; }
        public static class P
        {
            static readonly List<Row> Rows = new();
            static void Fill(string root) { foreach (var zip in Directory.EnumerateFiles(root, "*.zip")) Rows.Add(new Row { SnapshotPath = zip, FolderPath = Path.GetDirectoryName(zip)! }); }
            static void Use(Row row) { File.ReadAllText(row.SnapshotPath!); }
            public static void Main(string[] args) { Fill(args[0]); Use(Rows[0]); }
        }
        """;

    private const string Picked = """
        using System; using System.IO; using Microsoft.Win32;
        namespace App;
        public sealed class Row { public string? SnapshotPath; public bool Pending; }
        public static class Copies
        {
            public static void Keep(string picked)
            {
                var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "kept", Path.GetFileName(picked));
                File.Copy(picked, target);
            }
            public static void Beside(string picked)
            {
                var folder = Path.GetDirectoryName(picked)!;
                File.WriteAllText(Path.Combine(folder, Path.GetFileNameWithoutExtension(picked) + "-OLD.txt"), "x");
            }
            public static void Read(Row? row)
            {
                if (row is not { Pending: false, SnapshotPath: { } source }) return;
                File.ReadAllBytes(source);
            }
        }
        public static class Program
        {
            public static void Main()
            {
                var dialog = new OpenFileDialog();
                if (dialog.ShowDialog() != true) return;
                Copies.Keep(dialog.FileName);
                Copies.Beside(dialog.FileName);
                Copies.Read(new Row { SnapshotPath = dialog.FileName });
            }
        }
        """;

    private static Finding At(ScanReport report, string source, string code, string? call = null) =>
        report.Findings.Single(f => f.Line == Fixture.LineOf(source, code) && (call is null || f.Call.Contains(call, StringComparison.Ordinal)));

    [Test]
    public static void AKnownFolderStaysInFrontWhenAnotherFileOnlyGivesTheName()
    {
        // Path.Combine(Downloads, StagedName(source)): source is a file found elsewhere; only its name is used.
        var report = Fixture.Scan(("a.cs", Staging));
        var write = At(report, Staging, "File.WriteAllBytes(temp", "WriteAllBytes");
        Assert.Equal("user's Downloads › a name taken from a file found at run time + -pub + .zip + .partial", write.Target, "what is written");
        var move = At(report, Staging, "File.WriteAllBytes(temp", "Move");
        Assert.Equal("user's Downloads › a name taken from a file found at run time + -pub + .zip", move.Target, "where it is moved to");
        foreach (var line in report.Overview.Lines.Where(l => l.Changes is not null))
            Assert.Lacks("the command line", line.Changes!.Text, "the Overview's changes: nothing is written into the scanned folder");
    }

    [Test]
    public static void APickedFilesNameInsideAnotherFolderIsSaidAsThat()
    {
        var report = Fixture.Scan(("e.cs", Picked));
        Assert.Equal("user's Documents › kept › a name taken from what the user picks", At(report, Picked, "File.Copy(picked, target)").Target,
            "Path.Combine(Documents, \"kept\", Path.GetFileName(picked))");
        // The folder is the picked file's own: the place still starts with the pick.
        Assert.Equal("a file or folder the user picks + -OLD.txt", At(report, Picked, "-OLD.txt").Target, "a file beside the picked one");
    }

    [Test]
    public static void ATupleElementsLabelIsNotAMemberOfThatName()
    {
        // (a.AppName, Source: a.SnapshotPath!) beside a class with a property Source set to "built-in" and "Tool.json".
        var report = Fixture.Scan(("a.cs", Staging));
        var read = At(report, Staging, "foreach (var (name, source) in sources)");
        Assert.Lacks("built-in", read.Target, "the read");
        Assert.Lacks("Tool.json", read.Target, "the read");
        Assert.Equal("files found at run time in the command line matching *.zip", read.Target, "the element after the label, followed");
        Assert.Equal(Scope.User, read.Scope, "its scope");
    }

    [Test]
    public static void AVariableOfAPropertyPatternIsThatProperty()
    {
        var report = Fixture.Scan(("e.cs", Picked));
        var read = At(report, Picked, "File.ReadAllBytes(source)");
        Assert.Equal("a file or folder the user picks", read.Target, "row is not { SnapshotPath: { } source }");
    }

    [Test]
    public static void AValueIsFollowedThroughATupleMadeInASelect()
    {
        // known = _apps.Select(a => (a.FolderPath, a.Pending)), taken apart in the method it's handed to.
        var report = Fixture.Scan(("a.cs", Staging));
        var list = At(report, Staging, "Directory.GetDirectories(folder)");
        Assert.True(list.Legibility != Legibility.Untraced, "traced");
        Assert.Contains("files found at run time in the command line", list.Target, "the folder of a file found there");
    }

    [Test]
    public static void AValueIsFollowedThroughADictionarysKeys()
    {
        // foreach (var (folder, last) in watcher.Touched()), Touched() => _touched.Select(p => (p.Key, p.Value)),
        // _touched.AddOrUpdate(appFolder, utc, …).
        var report = Fixture.Scan(("b.cs", Watching));
        var list = At(report, Watching, "Directory.GetFiles(folder)");
        Assert.Equal(Legibility.PartlyClear, list.Legibility, "its grade");
        Assert.Equal("files found at run time in the command line", list.Target, "the folders marked");
    }

    [Test]
    public static void ALoopVariableIsFoundInsideAnInitializer()
    {
        var report = Fixture.Scan(("d.cs", OneLine));
        var read = At(report, OneLine, "File.ReadAllText(row.SnapshotPath!)");
        Assert.Equal("files found at run time in the command line matching *.zip", read.Target, "foreach (var zip in …) Rows.Add(new Row { SnapshotPath = zip })");
    }

    [Test]
    public static void ThreePlacesAreAllNamed()
    {
        const string three = """
            using System; using System.IO; using Microsoft.Win32;
            namespace App;
            public static class Reader { public static byte[] Load(string path) => File.ReadAllBytes(path); }
            public static class Program
            {
                public static void Main(string[] args)
                {
                    Reader.Load(args[0]);
                    var dialog = new OpenFileDialog();
                    if (dialog.ShowDialog() == true) Reader.Load(dialog.FileName);
                    Reader.Load(Path.Combine(AppContext.BaseDirectory, "start.bin"));
                }
            }
            """;
        var report = Fixture.Scan(("a.cs", three));
        Assert.Equal("3 places: the command line; a file or folder the user picks; exe folder › start.bin", report.Of(FindingKind.FileRead).Single().Target, "the helper's target");
    }

    [Test]
    public static void TheReportsExplainHowATargetIsWritten()
    {
        var report = Fixture.Scan(("e.cs", Picked));
        var export = AiExport.Build(report);
        Assert.Contains("Targets: A target is put together from where a value starts", export, "the AI report's terms");
        Assert.Contains("\"a name taken from …\" is a file name made from another value", export, "the newer phrases");
        Assert.Contains("\"a setting (Name)\" is a part read from the app's settings", export, "the newer phrases");
    }

    private const string Archive = """
        using System; using System.IO; using Microsoft.Win32;
        namespace App;
        public static class Archive
        {
            public static string Root => Path.Combine(AppContext.BaseDirectory, "debug");
            public static string SnapshotFolder(string root, string snapshotDirectory)
            {
                var full = Path.GetFullPath(snapshotDirectory).TrimEnd(Path.DirectorySeparatorChar);
                var snapshot = Path.GetFileName(full);
                var site = Path.GetFileName(Path.GetDirectoryName(full) ?? string.Empty);
                return site.Length == 0 ? Path.Combine(root, snapshot) : Path.Combine(root, site, snapshot);
            }
            public static void CopyFolder(string source, string target)
            {
                Directory.CreateDirectory(target);
                foreach (var entry in Directory.EnumerateFileSystemEntries(source))
                {
                    var destination = Path.Combine(target, Path.GetFileName(entry));
                    if (Directory.Exists(entry)) CopyFolder(entry, destination);
                    else File.Copy(entry, destination, overwrite: false);
                }
            }
        }
        public static class Program
        {
            public static void Main()
            {
                var dialog = new OpenFolderDialog();
                if (dialog.ShowDialog() != true) return;
                var snapshotDirectory = dialog.FolderName;
                var archive = Archive.SnapshotFolder(Archive.Root, snapshotDirectory);
                var size = new FileInfo(Path.Combine(archive, "baseline.txt")).Length;
                Archive.CopyFolder(snapshotDirectory, Path.Combine(archive, "run-001"));
            }
        }
        """;

    [Test]
    public static void APickedFoldersNameUnderTheExeFolderKeepsThePlaceAndTheScope()
    {
        // SnapshotFolder(Root, picked) uses the picked folder for two names under exe folder › debug, nothing more.
        var report = Fixture.Scan(("a.cs", Archive));
        var size = At(report, Archive, "new FileInfo(Path.Combine(archive");
        Assert.Equal("exe folder › debug › a name taken from what the user picks › baseline.txt", size.Target, "the file whose size is read");
        Assert.Equal(Scope.App, size.Scope, "its scope: the picked folder only gives names");
    }

    [Test]
    public static void AMethodThatCallsItselfKeepsTheFolderItWasGiven()
    {
        // CopyFolder(entry, Path.Combine(target, Path.GetFileName(entry))) inside CopyFolder: the same folder, one level on.
        var report = Fixture.Scan(("a.cs", Archive));
        var copy = At(report, Archive, "File.Copy(entry, destination");
        Assert.Equal("exe folder › debug › a name taken from what the user picks › run-001 › a name taken from a file found at run time", copy.Target, "where the files are copied to");
        Assert.Equal(Scope.App, copy.Scope, "its scope");
        var list = At(report, Archive, "Directory.EnumerateFileSystemEntries(source)");
        Assert.Equal(Scope.User, list.Scope, "what is read is the picked folder");
        Assert.Contains("a file or folder the user picks", list.Target, "what is read is the picked folder");
    }

    [Test]
    public static void AFileInfoMadeInPlaceKeepsTheFilesName()
    {
        const string code = """
            using System; using System.IO;
            namespace App;
            public static class P
            {
                public static void Main()
                {
                    var archive = Path.Combine(AppContext.BaseDirectory, "debug");
                    var size = new FileInfo(Path.Combine(archive, "baseline.txt")).Length;
                    var marker = Path.Combine(archive, "baseline.txt");
                    var other = new FileInfo(marker).Length;
                }
            }
            """;
        var report = Fixture.Scan(("b.cs", code));
        foreach (var read in report.Of(FindingKind.FileRead))
            Assert.Equal("exe folder › debug › baseline.txt", read.Target, "new FileInfo(Path.Combine(archive, \"baseline.txt\")).Length, and the same through a variable");
        Assert.Equal(2, report.Of(FindingKind.FileRead).Count(), "the two reads");
    }

    [Test]
    public static void ASaveThatCallsAnotherSaveIsReportedOnceWhereItWrites()
    {
        // model.Save → document.Save → Store.Save, which writes. Both calls of the repo's own Save go; the write stays.
        // The calls are noted from several threads, and which was looked at first used to decide whether the outer
        // one stayed: in a large repo, about one scan in three. A repo this small doesn't show that order changing, so
        // this test holds the outcome; the order was checked by scanning the large repo eight times.
        const string store = """
            using System.IO;
            namespace App;
            public static class Store { public static void Save(string path, string text) { File.WriteAllText(path, text); } }
            """;
        const string document = """
            namespace App;
            public sealed class Document
            {
                public void Save(string path)
                {
                    Store.Save(path, "x");
                }
            }
            """;
        const string model = """
            using System.IO;
            namespace App;
            public sealed class Model
            {
                private readonly Document document = new();
                public string FilePath = Path.Combine(System.AppContext.BaseDirectory, "app.json");
                public void Save()
                {
                    document.Save(FilePath);
                }
            }
            public static class Program { public static void Main() { new Model().Save(); } }
            """;
        string? first = null;
        for (int run = 0; run < 5; run++)
        {
            var report = Fixture.Scan(("Store.cs", store), ("Document.cs", document), ("Model.cs", model));
            var seen = string.Join(" | ", report.Findings.OrderBy(f => f.File).ThenBy(f => f.Line).Select(f => $"{f.File}:{f.Line} {f.Call} {f.Target}"));
            first ??= seen;
            Assert.Equal(first, seen, "run " + run);
        }
        Assert.Lacks("document.Save", first!, "the calls of the repo's own Save");
        Assert.Contains("File.WriteAllText exe folder › app.json", first!, "the write itself, where it stands");
    }
}
