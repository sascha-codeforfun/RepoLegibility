using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>
/// How far a finding reaches, where that isn't what it looks like: the profile new accounts are copied from, the
/// key named .DEFAULT, and an app that talks only inside the local network.
/// </summary>
public static class ReachTests
{
    private const string Code = """
        using System; using System.IO; using System.Net.Http; using System.Net.Sockets; using Microsoft.Win32;
        namespace App;
        public static class Program
        {
            public static void Main()
            {
                File.WriteAllText(@"C:\Users\Default\AppData\Roaming\tool.ini", "x");
                File.Copy("seed.dat", Path.Combine(@"C:\Users\Default", "NTUSER.DAT"), true);
                using var key = Registry.Users.CreateSubKey(@".DEFAULT\Software\Tool");
                key.SetValue("Greeting", "hello");
                File.WriteAllText(@"C:\Users\Public\note.txt", "x");
                new HttpClient().GetStringAsync("http://localhost:8080/status").Wait();
                using var client = new TcpClient("192.168.1.20", 9100);
            }
        }
        """;

    private static ScanReport Scan() => Fixture.Scan(("a.cs", Code));

    private static OverviewAnswer Answer(ScanReport report, string question) => report.Overview!.Answers.Single(a => a.Question == question);

    [Test]
    public static void AWriteToTheDefaultProfileReachesEveryNewAccount()
    {
        var report = Scan();
        foreach (var code in new[] { "tool.ini", "NTUSER.DAT" })
        {
            var write = report.Findings.Single(f => f.Line == Fixture.LineOf(Code, code));
            Assert.Contains(Names.NewAccountsNote, string.Join(" / ", write.Notes), "the note on " + code);
            Assert.Equal(Scope.Admin, write.Scope, "only an administrator can write there: " + code);
        }
        // A folder every user can write to is not that.
        var shared = report.Findings.Single(f => f.Line == Fixture.LineOf(Code, "note.txt"));
        Assert.Lacks(Names.NewAccountsNote, string.Join(" / ", shared.Notes), "C:\\Users\\Public");
        Assert.Contains("It writes to the profile new user accounts are copied from (C:\\Users\\Default), so every account created afterwards starts with that change.",
            Answer(report, Overview.MachineWideQuestion).Answer, "the Overview's answer");
    }

    [Test]
    public static void TheKeyNamedDefaultIsTheSystemAccountsNotNewUsers()
    {
        var report = Scan();
        var write = report.Findings.Single(f => f.Line == Fixture.LineOf(Code, "key.SetValue"));
        Assert.Contains(Names.SystemAccountNote, string.Join(" / ", write.Notes), "the note");
        Assert.Lacks(Names.NewAccountsNote, string.Join(" / ", write.Notes), "the other note");
        Assert.Contains("It writes to the system account's profile (HKEY_USERS\\.DEFAULT), which the sign-in screen uses.",
            Answer(report, Overview.MachineWideQuestion).Answer, "the Overview's answer");
    }

    [Test]
    public static void AnAppThatTalksOnlyInsideTheLocalNetworkIsNotSaidToHaveNoConnection()
    {
        var answer = Answer(Scan(), "Does it go on the internet?");
        Assert.True(answer.Answer.StartsWith("Not the internet: it connects only inside the local network (", StringComparison.Ordinal), answer.Answer);
        Assert.Contains("192.168.1.20", answer.Answer, "where it connects");
        Assert.Equal(2, answer.Findings.Count, "the findings the answer names");

        var none = Fixture.Scan(("a.cs", "public static class P { public static void Main() { System.IO.File.ReadAllText(\"a.txt\"); } }"));
        Assert.Equal("No: no network connection found, to the internet or the local network.", Answer(none, "Does it go on the internet?").Answer, "no network use at all");
        Assert.Equal("No individual findings that, taken together, add up to anything relevant (as far as the scan can tell).", none.Overview!.Headline, "the headline where nothing combines");
    }

    [Test]
    public static void TheTermsSayWhatLocalNetworkMeansAndWhereALibraryIsLookedFor()
    {
        var export = AiExport.Build(Scan());
        Assert.Contains("A drive letter counts as this computer; whether it is mapped to a network share is decided where the app runs, not in the source.", export, "what local network means");
        // Where Windows looks for a library is said only where native code is found.
        Assert.Lacks("then along the system's PATH variable", export, "the library search order without native code");
        var native = Fixture.Scan(("a.cs", "using System.Runtime.InteropServices; public static class P { [DllImport(\"dwmapi.dll\")] static extern int F(); public static void Main() { F(); } }"));
        Assert.Contains("then along the system's PATH variable", AiExport.Build(native), "the library search order with native code");
    }
}
