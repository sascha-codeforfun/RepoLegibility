using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>
/// What a scan of another app showed the tool didn't see, or said wrongly: objects made with new(…) alone, calls on
/// a FileInfo or DirectoryInfo, folder watchers, a text box the code fills, a host the code checks. One case each.
/// </summary>
public static class GapTests
{
    private const string Shapes = """
        using System; using System.Collections.Generic; using System.IO; using System.Text.RegularExpressions;
        namespace App;
        public static class SharedRead
        {
            public static FileStream Open(string path) =>
                new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
            public static void Write(string path) { FileStream f = new(path, FileMode.Create); f.Dispose(); }
            public static void Start() { System.Diagnostics.ProcessStartInfo psi = new("tool.exe"); System.Diagnostics.Process.Start(psi); }
        }
        public sealed class HistoryWatcher
        {
            private readonly FileSystemWatcher _watcher;
            public HistoryWatcher(string root) { _watcher = new FileSystemWatcher(root) { IncludeSubdirectories = true }; }
        }
        public static class Locator
        {
            public static IEnumerable<FileInfo> Walk(string folder)
            {
                var pending = new Stack<DirectoryInfo>();
                pending.Push(new DirectoryInfo(folder));
                while (pending.Count > 0)
                {
                    var dir = pending.Pop();
                    foreach (var sub in dir.EnumerateDirectories()) pending.Push(sub);
                    foreach (var file in dir.EnumerateFiles()) yield return file;
                }
            }
            public static DateTime Stamp(string folder) => Directory.GetLastWriteTimeUtc(folder);
            public static long Size(string path) => new FileInfo(path).Length;
        }
        public sealed class Spread
        {
            public double Mean;
            public override string ToString() => $"mean {Mean:0.00}" + Palette.Name(3);
        }
        public static class Palette { public static string Name(int dst) => Deep.One(dst); }
        public static class Deep { public static string One(int rgba8) => rgba8.ToString(); }
        public static class Standard
        {
            public static string BackupName { get; set; } = "{yyyy-MM-dd}-REPO.zip";
            public static string FormatName(string pattern, DateTime when) =>
                Regex.Replace(pattern, @"\{([^{}]+)\}", m =>
                {
                    try { return when.ToString(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture); }
                    catch (FormatException) { return m.Value; }
                });
            public static void Backup()
            {
                var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", FormatName(BackupName, DateTime.Now));
                File.WriteAllBytes(target + ".partial", new byte[1]);
            }
        }
        public static class Program
        {
            public static void Main(string[] args)
            {
                using var s = SharedRead.Open(args[0]); SharedRead.Write("out.bin"); SharedRead.Start();
                new HistoryWatcher(args[0]); foreach (var f in Locator.Walk(args[0])) { } Locator.Stamp(args[0]); Locator.Size(args[0]);
                Standard.Backup();
            }
        }
        """;

    private const string Window = """
        using System; using System.IO; using System.Net.Http; using System.Threading.Tasks;
        namespace App;
        public partial class ImagePickWindow
        {
            private readonly string? _snapshot;
            private ImagePickWindow(string appName, string? snapshotPath) { _snapshot = snapshotPath; }
            public object? Owner { get; set; }
            public static void Show(object owner, string appName, string? snapshotPath)
            {
                var window = new ImagePickWindow(appName, snapshotPath) { Owner = owner };
                window.Open();
            }
            private void Open() { File.ReadAllBytes(_snapshot!); }
        }
        public static class PackageFeed
        {
            private const string Host = "api.nuget.org";
            private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false });
            private static Uri Checked(string address) =>
                Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                && uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase)
                    ? uri
                    : throw new InvalidOperationException($"An address outside {Host} was named and not followed.");
            public static async Task<string> Page(string next) => await Client.GetStringAsync(Checked(next));
        }
        public static class Program
        {
            public static async Task Main(string[] args)
            {
                ImagePickWindow.Show(new object(), "x", Path.Combine(AppContext.BaseDirectory, "snap.zip"));
                await PackageFeed.Page(Console.ReadLine()!);
            }
        }
        """;

    private const string Names = """
        using System; using System.IO; using System.Runtime.CompilerServices; using System.Windows.Controls;
        namespace App;
        public partial class MainWindow
        {
            private TextBox PathBox = new();
            private void Browse()
            {
                var dialog = new Microsoft.Win32.OpenFolderDialog();
                if (dialog.ShowDialog() == true) PathBox.Text = dialog.FolderName;
            }
            private void Run() { Reader.Load(PathBox.Text); }
        }
        public static class Reader
        {
            public static void Load(string folder) => File.ReadAllText(Path.Combine(folder, "notes.txt"));
            public static void Maybe(string? extra)
            {
                var path = extra ?? Path.Combine(AppContext.BaseDirectory, "default.txt");
                File.ReadAllText(path);
            }
            public static string Pick(bool wide, string name) => wide ? name + ".wide" : name;
            public static void Flagged() { File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Pick(Environment.Is64BitProcess, "table"))); }
            public static void Log(string text, [CallerMemberName] string member = "") { File.AppendAllText(Path.Combine(AppContext.BaseDirectory, member + ".log"), text); }
            public static void Temp() { File.WriteAllText(Path.Combine(Path.GetTempPath(), "app-" + Guid.NewGuid().ToString("N")), "x"); }
        }
        public static class Program
        {
            public static void Main() { Reader.Maybe(null); Reader.Flagged(); Reader.Log("x"); Reader.Temp(); }
        }
        """;

    private static Finding At(ScanReport report, string source, string code, string? call = null) =>
        report.Findings.Single(f => f.Line == Fixture.LineOf(source, code) && (call is null || f.Call.Contains(call, StringComparison.Ordinal)));

    [Test]
    public static void NewWithoutATypeNameIsStillTheTypeItMakes()
    {
        var report = Fixture.Scan(("a.cs", Shapes));
        var read = At(report, Shapes, "new(path, FileMode.Open");
        Assert.Equal(FindingKind.FileRead, read.Kind, "new(path, FileMode.Open, FileAccess.Read …) in a method that returns a FileStream");
        Assert.Equal("the command line", read.Target, "what it opens");
        var write = At(report, Shapes, "FileStream f = new(", "FileStream");
        Assert.Equal(FindingKind.FileWrite, write.Kind, "FileStream f = new(path, FileMode.Create)");
        Assert.Equal("tool.exe", report.One(FindingKind.Process, "tool.exe").Target, "ProcessStartInfo psi = new(\"tool.exe\")");
    }

    [Test]
    public static void AFolderWatcherIsAFinding()
    {
        var report = Fixture.Scan(("a.cs", Shapes));
        var watch = At(report, Shapes, "new FileSystemWatcher(root)");
        Assert.Equal(FindingKind.FolderListing, watch.Kind, "the watcher");
        Assert.Equal("Watches a folder for changes: the command line.", watch.Summary, "what it says");
        Assert.Contains("Subfolders are included.", string.Join(" / ", watch.Notes), "IncludeSubdirectories = true");
    }

    [Test]
    public static void CallsOnAFolderOrFileObjectAreFindings()
    {
        var report = Fixture.Scan(("a.cs", Shapes));
        Assert.Equal(FindingKind.FolderListing, At(report, Shapes, "dir.EnumerateDirectories()").Kind, "dir.EnumerateDirectories() on a DirectoryInfo popped from a stack");
        var files = At(report, Shapes, "dir.EnumerateFiles()");
        Assert.Equal(FindingKind.FolderListing, files.Kind, "dir.EnumerateFiles()");
        Assert.Contains("the command line", files.Target, "where the walk starts");
    }

    [Test]
    public static void SizeAndDatesOfAFileAreReads()
    {
        var report = Fixture.Scan(("a.cs", Shapes));
        var stamp = At(report, Shapes, "Directory.GetLastWriteTimeUtc(folder)");
        Assert.Equal(FindingKind.FileRead, stamp.Kind, "Directory.GetLastWriteTimeUtc");
        Assert.Equal("Reads a file's size or dates: the command line.", stamp.Summary, "what it says");
        var size = At(report, Shapes, "new FileInfo(path).Length");
        Assert.Equal(FindingKind.FileRead, size.Kind, "new FileInfo(path).Length");
        Assert.Equal("the command line", size.Target, "which file");
    }

    [Test]
    public static void AToStringOfAnotherTypeIsNotFollowed()
    {
        // when.ToString(…) inside the lambda is DateTime's; Spread.ToString in the same repo is not what's called.
        var report = Fixture.Scan(("a.cs", Shapes));
        var backup = At(report, Shapes, "File.WriteAllBytes(target");
        Assert.Equal("user's profile › Downloads › … + .partial", backup.Target, "the backup's place");
        Assert.Lacks("mean", backup.Target, "a text from Spread.ToString");
    }

    [Test]
    public static void AConstructorCallWithAnInitializerIsACall()
    {
        var report = Fixture.Scan(("b.cs", Window));
        var read = report.Of(FindingKind.FileRead).Single();
        Assert.Equal("exe folder › snap.zip", read.Target, "what new ImagePickWindow(appName, snapshotPath) { Owner = owner } hands on");
        Assert.Equal(Legibility.Clear, read.Legibility, "its grade");
    }

    [Test]
    public static void AHostTheCodeChecksIsNamed()
    {
        var report = Fixture.Scan(("b.cs", Window));
        var net = report.Of(FindingKind.Network).Single();
        Assert.Equal("api.nuget.org › a path decided while it runs", net.Target, "the address");
        Assert.Equal(Legibility.PartlyClear, net.Legibility, "its grade");
        Assert.Contains("The host is fixed: Checked (App/b.cs:21) throws for any other.", string.Join(" / ", net.Reasons), "why");
        var internet = report.Overview.Answers.Single(a => a.Question.Contains("internet", StringComparison.Ordinal));
        Assert.Contains("api.nuget.org", internet.Answer, "the Overview's answer");
    }

    [Test]
    public static void ATextBoxTheCodeFillsIsFollowedToWhatFillsIt()
    {
        var report = Fixture.Scan(("c.cs", Names));
        var read = At(report, Names, "notes.txt");
        Assert.Equal("a file or folder the user picks or types › notes.txt", read.Target, "typed into the box, or put there by the folder dialog");
    }

    [Test]
    public static void NullPassedSomewhereElseIsNotClaimedHere()
    {
        var report = Fixture.Scan(("c.cs", Names));
        var read = At(report, Names, "File.ReadAllText(path)");
        Assert.Equal("exe folder › default.txt", read.Target, "extra ?? the default, called with null");
        Assert.Lacks("null is passed", read.Target + string.Join(" ", read.Notes) + string.Join(" ", read.Reasons), "a claim about null");
    }

    [Test]
    public static void ATextPassedToAMethodStandsWhereTheMethodPutsIt()
    {
        var report = Fixture.Scan(("c.cs", Names));
        Assert.Equal("exe folder › table + .wide", At(report, Names, "Pick(Environment.Is64BitProcess").Target, "name + \".wide\" with name = table");
    }

    [Test]
    public static void ANameTheCompilerFillsInIsSaidSo()
    {
        var report = Fixture.Scan(("c.cs", Names));
        var log = At(report, Names, "File.AppendAllText");
        Assert.Equal("exe folder › … + .log", log.Target, "member + \".log\" inside the exe folder");
        Assert.Contains("which the compiler fills in with the calling method's name", string.Join(" / ", log.Reasons), "why");
    }

    [Test]
    public static void ANameThatGoesOnWithSomethingUnfixedIsMarked()
    {
        var report = Fixture.Scan(("c.cs", Names));
        Assert.Equal("temp folder › app- + …", At(report, Names, "Guid.NewGuid()").Target, "\"app-\" + Guid.NewGuid()");
        var files = string.Join(" | ", report.Overview.Lines.Select(l => l.Changes?.Text));
        Assert.Contains("temp folder › app- + …", files, "the Overview's line");
    }

    private const string Settings = """
        using System; using System.IO; using System.Net.Http; using System.Text.Json;
        namespace App;
        public sealed class AppSettings
        {
            public string OutputName { get; set; } = "out.txt";
            public static AppSettings Load()
            {
                var portable = Path.Combine(AppContext.BaseDirectory, "Tool.json");
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(portable)) ?? new AppSettings();
            }
        }
        public static class Program
        {
            public static void Main()
            {
                var settings = AppSettings.Load();
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, settings.OutputName), "x");
                new HttpClient().GetStringAsync("https://example.org/feed").Wait();
            }
        }
        """;

    [Test]
    public static void TheSettingsFileIsTheOneTheSettingsAreReadFrom()
    {
        var report = Fixture.ScanFiles(("App/App.csproj", Fixture.Project), ("App/a.cs", Settings), ("App/settings.json", "{}"));
        var write = At(report, Settings, "File.WriteAllText");
        Assert.Equal("exe folder › a setting (OutputName), by default out.txt", write.Target, "a name taken from a setting, with the default the source writes");
        Assert.Contains("its settings file (Tool.json)", write.WhoDecides ?? "", "who decides");
    }

    [Test]
    public static void AReadmeThatDeclaresWhatTheFindingsShowIsAcknowledged()
    {
        var report = Fixture.ScanFiles(("App/App.csproj", Fixture.Project), ("App/a.cs", Settings),
            ("README.md", "# Tool\n\n## Before you build or run it\n\n- **Talks to other computers:** downloads the feed from example.org.\n"));
        var readme = report.Overview.Answers.Single(a => a.Question.Contains("README", StringComparison.Ordinal));
        Assert.Contains("It declares that it talks to other computers, and the findings show the same.", readme.Answer, "the answer");
    }
}
