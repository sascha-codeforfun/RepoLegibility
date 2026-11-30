using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>The property as a whole: the count behind the pills, the Overview's question, Facts and the exports.</summary>
public static class OutsideChecksTests
{
    private const string Clean = """
        using System.IO;
        namespace App;
        public static class Program
        {
            public static void Main(string[] args) => File.WriteAllText("out.txt", "done");
        }
        """;

    private const string Mixed = """
        using System;
        using System.Runtime.CompilerServices;
        using System.Runtime.InteropServices;
        namespace App;
        internal static class Native
        {
            [DllImport("dwmapi.dll")]
            private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

            [DllImport("kernel32.dll")]
            private static extern bool Beep(int frequency, int duration);

            public static void Dark(IntPtr h) { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); Beep(440, 100); }
            public static string Cast(object o) => Unsafe.As<string>(o);
            public static unsafe int Peek(int* p) => *p;
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046")]
        internal interface IShellLinkW
        {
        }

        internal static class Links
        {
            public static void Make(object o) { var link = (IShellLinkW)o; GC.KeepAlive(link); }
        }
        """;

    [Test]
    public static void ACleanRepoShowsNothingOfIt()
    {
        var report = Fixture.Scan(("Program.cs", Clean));
        Assert.Equal(0, report.OutsideChecks, "count behind the pills");
        Assert.Empty(FactsText.Size(report).Where(r => r.Label == "Native code").Select(r => r.Value), "a Native code row in Facts");
        var answer = report.Overview!.Answers.Single(a => a.Question == ChecksScan.Question);
        Assert.Equal("No: no native code, no COM and no unchecked memory in the source.", answer.Answer);
        Assert.False(answer.Notable, "a plain no has the green dot");
        Assert.Empty(report.Findings.SelectMany(f => f.Marks()).Where(m => m.Contains("checks", StringComparison.Ordinal)), "marks");
    }

    [Test]
    public static void TheCountCoversNativeCodeComAndUncheckedMemory()
    {
        var report = Fixture.Scan(("Mixed.cs", Mixed));
        var outside = report.Findings.Where(f => f.OutsideChecks).ToList();
        // dwmapi.dll, kernel32.dll, Unsafe.As, the unsafe method, IShellLinkW.
        Assert.Equal(5, outside.Count, "findings: " + string.Join(" | ", outside.Select(f => f.Target)));
        Assert.Equal(5, report.OutsideChecks, "count behind the pills");
        Assert.Equal("Com,NativeCode,UncheckedMemory", string.Join(",", outside.Select(f => f.Kind.ToString()).Distinct().OrderBy(k => k)), "kinds");
        foreach (var f in outside)
            Assert.True(f.Marks().Contains("outside C#'s checks"), f.Target + " carries the mark");
        // The property changes neither legibility nor scope: a file write stays what it was, and so do these.
        Assert.Empty(outside.Where(f => f.Legibility != Legibility.Clear).Select(f => f.Target), "legibility other than Clear");
    }

    [Test]
    public static void TheOverviewAnswersInPlainWordsAndAmber()
    {
        var report = Fixture.Scan(("Mixed.cs", Mixed));
        var answer = report.Overview!.Answers.Single(a => a.Question == ChecksScan.Question);
        Assert.Equal(
            "Yes: it calls into 2 native libraries (dwmapi.dll, kernel32.dll); it uses Windows components through COM in 1 place (shortcut files (.lnk)); "
            + "it works on memory without C#'s type or bounds checks in 2 places. " + ChecksScan.CarefulLook, answer.Answer);
        Assert.True(answer.Notable, "amber");
        Assert.False(answer.Serious, "never red on its own");
        Assert.Equal(5, answer.Findings.Count, "the findings behind the answer");
    }

    [Test]
    public static void WhatIsOnlyDeclaredIsSaidApartSoTheAnswerAgreesWithThePill()
    {
        const string declared = """
            using System;
            using System.Runtime.InteropServices;
            namespace App;
            internal static class Idle
            {
                [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
                public static void Look() { var fw = Type.GetTypeFromProgID("HNetCfg.FwPolicy2"); }
            }
            [ComImport, Guid("98325047-C671-4174-8D81-DEFCD3F03186")]
            internal interface INetFwPolicy2 { }
            """;
        // Nothing used: not a plain no, since the pill counts three.
        var idle = Fixture.Scan(("Idle.cs", declared));
        var answer = idle.Overview!.Answers.Single(a => a.Question == ChecksScan.Question);
        Assert.Equal(3, idle.OutsideChecks, "the pill");
        Assert.Equal("Not in what it uses, but the source declares 3 such places it doesn't use (user32.dll, HNetCfg.FwPolicy2, Windows Firewall): "
                     + "something it can do, not something it does.", answer.Answer);
        Assert.True(answer.Notable, "amber");
        Assert.Equal(3, answer.Findings.Count, "the findings behind the answer");

        // Some used, some not: the answer counts both, like the pill.
        var both = Fixture.Scan(("Idle.cs", declared), ("Mixed.cs", Mixed));
        answer = both.Overview!.Answers.Single(a => a.Question == ChecksScan.Question);
        Assert.Contains("in 2 places. 3 more are declared but not used in this source (user32.dll, HNetCfg.FwPolicy2, Windows Firewall). None of that is wrong", answer.Answer);
        Assert.Equal(both.OutsideChecks, answer.Findings.Count, "the answer shows what the pill counts");
    }

    [Test]
    public static void ComponentsAreNamedBeforeInterfacesAndPointers()
    {
        const string source = """
            using System;
            using System.Runtime.InteropServices;
            namespace App;
            internal static class Order
            {
                public static object Attach(IntPtr unknown) => Marshal.GetObjectForIUnknown(unknown);
                public static void Go(object o) { ((IHelper)o).Run(); ((ITaskService)o).Connect(); }
            }
            [ComImport, Guid("DEADBEEF-0000-4000-8000-000000000000")]
            internal interface IHelper { void Run(); }
            [ComImport, Guid("2FABA4C7-4DA9-4013-9697-20CC3FD40F85")]
            internal interface ITaskService { void Connect(); }
            """;
        var report = Fixture.Scan(("Order.cs", source));
        var answer = report.Overview!.Answers.Single(a => a.Question == ChecksScan.Question);
        Assert.Contains("through COM in 3 places (Task Scheduler, IHelper, a COM object behind a pointer)", answer.Answer);
        // The pointer's finding says who decides, so the "hidden in the code" answer reads as a sentence.
        var pointer = report.One(FindingKind.Com, "Marshal.GetObjectForIUnknown");
        Assert.Equal("A pointer handed over while the app runs; the source can't say which component is behind it.", pointer.WhoDecides ?? "");
        var hidden = report.Overview.Answers.Single(a => a.Question == "Is anything hidden in the code?");
        Assert.Contains("1 passage in the app can't be read in the source by nature: 1 depends on a pointer handed over while the app runs.", hidden.Answer);
        Assert.Lacks("can't tell what", hidden.Answer);
    }

    [Test]
    public static void AppearanceOnlyLibrariesAreSaidToBeThat()
    {
        const string source = """
            using System;
            using System.Runtime.InteropServices;
            namespace App;
            internal static class Title
            {
                [DllImport("dwmapi.dll")]
                private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
                public static void Dark(IntPtr h) { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }
            }
            """;
        var answer = Fixture.Scan(("Title.cs", source)).Overview!.Answers.Single(a => a.Question == ChecksScan.Question);
        Assert.Contains("Yes: it calls into 1 native library (dwmapi.dll), for the window's appearance only.", answer.Answer);
    }

    [Test]
    public static void FactsAndTheAiExportShowTheNewCounts()
    {
        var report = Fixture.Scan(("Mixed.cs", Mixed));
        var row = FactsText.Size(report).Single(r => r.Label == "Native code").Value;
        Assert.Contains("2 calls into Windows or other machine code (P/Invoke)", row);
        Assert.Contains("unsafe code in 1 place", row);
        Assert.Contains("checks bypassed in 1 place (Unsafe, MemoryMarshal, Marshal on a raw address)", row);
        Assert.Contains("1 COM type declared", row);

        var export = AiExport.Build(report);
        Assert.Contains("- P/Invoke declarations: 2; unsafe: 1; checks bypassed: 1; COM types declared: 1", export);
        Assert.Contains("- Outside C#'s checks: 5 (native code 2, COM 1, unchecked memory 2)", export);
        Assert.Contains(ChecksScan.Question, export);
        Assert.Contains("outside C#'s checks", export);
        Assert.Contains("Unchecked memory", export);
    }

    [Test]
    public static void OnlyUncheckedCallsStillGiveANativeCodeRow()
    {
        const string source = """
            using System.Runtime.InteropServices;
            namespace App;
            public static class Only
            {
                public static System.Span<int> Ints(System.Span<byte> b) => MemoryMarshal.Cast<byte, int>(b);
            }
            """;
        var report = Fixture.Scan(("Only.cs", source));
        Assert.Equal("checks bypassed in 1 place (Unsafe, MemoryMarshal, Marshal on a raw address)", FactsText.Size(report).Single(r => r.Label == "Native code").Value);
    }

    [Test]
    public static void TestCodeIsFoundButNotCounted()
    {
        const string testProject = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup>
              <ItemGroup><PackageReference Include="xunit" Version="2.9.3" /></ItemGroup>
            </Project>
            """;
        const string test = """
            using System.Runtime.CompilerServices;
            namespace App.Tests;
            public static class T { public static string A(object o) => Unsafe.As<string>(o); }
            """;
        var report = Fixture.ScanFiles(("App/App.csproj", Fixture.Project), ("App/Program.cs", Clean),
            ("App.Tests/App.Tests.csproj", testProject), ("App.Tests/T.cs", test));
        var f = report.One(FindingKind.UncheckedMemory, "Unsafe.As");
        Assert.Equal(Origin.Tests, f.Origin, "origin");
        Assert.Equal(0, report.OutsideChecks, "the pills count the shipped code only");
        Assert.False(report.Overview!.Answers.Single(a => a.Question == ChecksScan.Question).Notable, "the Overview speaks of the shipped app");
    }

    [Test]
    public static void KeysStayPutWhenCodeElsewhereChanges()
    {
        var before = Fixture.Scan(("Mixed.cs", Mixed));
        var after = Fixture.Scan(("Mixed.cs", "// a comment added on top\n\n" + Mixed.Replace("Beep(440, 100);", "Beep(880, 50);")));
        string Keys(ScanReport r) => string.Join(",", r.Findings.Where(f => f.OutsideChecks).Select(f => f.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(Keys(before), Keys(after), "keys");
    }
}

/// <summary>Source written to stall a scan: it must end in time, whatever it finds.</summary>
public static class HostileTests
{
    [Test]
    public static void DeeplyNestedBracketsDontStallTheScan()
    {
        var nested = "Unsafe.As" + new string('<', 4000) + "int" + new string('>', 3999) + "(o); "
                     + "MemoryMarshal.Cast" + string.Concat(Enumerable.Repeat("<a,", 3000)) + "(x);";
        var source = "namespace App;\npublic static class H\n{\n    public static void M(object o) { " + nested + " }\n"
                     + "    public static unsafe void N() " + new string('(', 5000) + " { }\n}\n";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = Fixture.Scan(("H.cs", source));
        Assert.True(clock.Elapsed.TotalSeconds < 20, $"the scan took {clock.Elapsed.TotalSeconds:0.0} s");
        Assert.True(report.Findings.Count >= 0, "a report came back");
    }
}
