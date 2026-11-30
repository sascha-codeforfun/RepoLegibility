using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>COM declared in the source: [ComImport] and its kin, ComWrappers, and Marshal's COM calls.</summary>
public static class ComTests
{
    private const string Source = """
        using System;
        using System.Runtime.InteropServices;
        using System.Runtime.InteropServices.Marshalling;
        namespace App;

        [ComImport, Guid("98325047-C671-4174-8D81-DEFCD3F03186"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        internal interface INetFwPolicy2
        {
            void RestoreLocalFirewallDefaults();
        }

        [ComImport]
        [Guid("e2b3c97f-6ae1-41ac-817a-f6f92166d7dd")]
        internal class NetFwPolicy2
        {
        }

        [ComImport]
        [Guid("11111111-2222-3333-4444-555555555555")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMystery
        {
            void Go();
        }

        [ComImport, Guid("2FABA4C7-4DA9-4013-9697-20CC3FD40F85")]
        internal interface ITaskService
        {
        }

        [ComImport, Guid("AAAAAAAA-2222-3333-4444-555555555555"), CoClass(typeof(WidgetClass))]
        internal interface IWidget
        {
        }

        [ComImport, Guid("BBBBBBBB-2222-3333-4444-555555555555")]
        internal class WidgetClass
        {
        }

        [GeneratedComInterface]
        [Guid("CCCCCCCC-2222-3333-4444-555555555555")]
        internal partial interface IModern
        {
            void Run();
        }

        [GeneratedComClass]
        internal partial class Offered : IModern
        {
            public void Run() { }
        }

        internal sealed class Plumbing : ComWrappers
        {
        }

        // An ordinary interface with a Guid is not COM by declaration.
        [Guid("DDDDDDDD-2222-3333-4444-555555555555")]
        internal interface IPlain
        {
        }

        internal static class Use
        {
            public static void Firewall()
            {
                var policy = (INetFwPolicy2)new NetFwPolicy2();
                policy.RestoreLocalFirewallDefaults();
            }

            public static void Mystery(object o) => ((IMystery)o).Go();
            public static IWidget Widget() => new IWidget();
            public static void Modern(IModern m) => m.Run();

            public static object Wrap(nint p) => Marshal.GetObjectForIUnknown(p);
            public static nint Hand(object o) => Marshal.GetIUnknownForObject(o);
            public static int Ask(nint p, Guid iid, out nint v) => Marshal.QueryInterface(p, in iid, out v);
        }
        """;

    private static ScanReport Scan() => Fixture.Scan(("Com.cs", Source));

    [Test]
    public static void EveryDeclaredComTypeIsReportedAtItsLine()
    {
        var report = Scan();
        foreach (var (name, attribute) in new[]
                 {
                     ("INetFwPolicy2", "[ComImport, Guid(\"98325047"), ("NetFwPolicy2", "[ComImport]"), ("IMystery", "[Guid(\"11111111"),
                     ("ITaskService", "[ComImport, Guid(\"2FABA4C7"), ("IWidget", "[ComImport, Guid(\"AAAAAAAA"), ("WidgetClass", "[ComImport, Guid(\"BBBBBBBB"),
                     ("IModern", "[GeneratedComInterface]"), ("Offered", "[GeneratedComClass]")
                 })
        {
            var f = report.Of(FindingKind.Com).SingleOrDefault(x => x.Call.EndsWith("] " + name, StringComparison.Ordinal))
                    ?? throw new AssertionException(name + ": not reported");
            // The line of the attribute that makes it COM; for IMystery that is the [ComImport] one line above its Guid.
            int expected = name == "IMystery" ? Fixture.LineOf(Source, attribute) - 1 : name == "NetFwPolicy2" ? 12 : Fixture.LineOf(Source, attribute);
            Assert.Equal(expected, f.Line, name + " line");
            Assert.True(f.OutsideChecks, name + " is outside C#'s checks");
            Assert.True(f.Key.StartsWith("C-", StringComparison.Ordinal), name + " key");
        }
        Assert.Equal(8, report.Metrics.ComTypes, "COM types counted");
        Assert.Empty(report.Of(FindingKind.Com).Where(f => f.Target.Contains("IPlain", StringComparison.Ordinal)).Select(f => f.Target), "an interface with only a Guid");
    }

    [Test]
    public static void AKnownGuidIsClearAndNamesTheComponent()
    {
        var report = Scan();
        var policy = report.One(FindingKind.Com, "] INetFwPolicy2");
        Assert.Equal(Legibility.Clear, policy.Legibility, "legibility");
        Assert.Equal(Scope.Admin, policy.Scope, "scope");
        Assert.Equal("Windows Firewall (HNetCfg.FwPolicy2) › INetFwPolicy2 {98325047-C671-4174-8D81-DEFCD3F03186}", policy.Target);
        Assert.Equal("Drives Windows Firewall through COM (interface INetFwPolicy2, declared here).", policy.Summary);
        Assert.True(policy.Direction.HasFlag(Direction.Runs), "direction");

        // A lower-case GUID is the same GUID; a class that is created says so.
        var made = report.One(FindingKind.Com, "] NetFwPolicy2");
        Assert.Equal(Legibility.Clear, made.Legibility, "class legibility");
        Assert.Equal("Creates the COM object NetFwPolicy2: Windows Firewall.", made.Summary);
    }

    [Test]
    public static void AnUnknownGuidIsRunTimeAndSaysWhy()
    {
        var f = Scan().One(FindingKind.Com, "] IMystery");
        Assert.Equal(Legibility.PartlyClear, f.Legibility, "legibility");
        Assert.Equal("IMystery {11111111-2222-3333-4444-555555555555}", f.Target);
        Assert.Contains("A GUID doesn't say which program it is", string.Join("\n", f.Reasons));
        Assert.False(f.Unused, "used");
    }

    [Test]
    public static void ADeclaredTypeNothingUsesIsMarkedNotUsed()
    {
        var f = Scan().One(FindingKind.Com, "] ITaskService");
        Assert.True(f.Unused, "not used in this source");
        Assert.Equal("Declares the COM interface ITaskService of Task Scheduler; not used in this source.", f.Summary);
        Assert.Equal(Direction.None, f.Direction, "direction");
    }

    [Test]
    public static void ACoClassSaysWhatNewCreates()
    {
        var f = Scan().One(FindingKind.Com, "] IWidget");
        Assert.Contains("[CoClass(typeof(WidgetClass))]: \"new IWidget()\" creates the COM object WidgetClass.", string.Join("\n", f.Notes));
    }

    [Test]
    public static void TheGeneratedFormsAreReported()
    {
        var report = Scan();
        Assert.Equal(Legibility.PartlyClear, report.One(FindingKind.Com, "] IModern").Legibility, "an interface with a GUID nobody knows");
        var offered = report.One(FindingKind.Com, "] Offered");
        Assert.Equal(Legibility.Clear, offered.Legibility, "the app's own class");
        Assert.Equal("Offers the app's own class Offered to COM callers.", offered.Summary);
    }

    [Test]
    public static void HandWrittenPlumbingIsReported()
    {
        var report = Scan();
        Assert.Equal(Fixture.LineOf(Source, "class Plumbing : ComWrappers"), report.One(FindingKind.Com, "ComWrappers Plumbing").Line, "ComWrappers line");
        var wrap = report.One(FindingKind.Com, "Marshal.GetObjectForIUnknown");
        Assert.Equal(Fixture.LineOf(Source, "Marshal.GetObjectForIUnknown"), wrap.Line, "line");
        Assert.Equal(Legibility.Opaque, wrap.Legibility, "which component is known only at run time");
        Assert.Equal(Legibility.Clear, report.One(FindingKind.Com, "Marshal.GetIUnknownForObject").Legibility, "handing out the app's own object");
        Assert.Equal(Legibility.Opaque, report.One(FindingKind.Com, "Marshal.QueryInterface").Legibility, "QueryInterface");
    }

    [Test]
    public static void ADeclaredFirewallInterfaceCountsAsASecurityChange()
    {
        var report = Scan();
        Assert.True(Combined.ChangesSecurity(report.One(FindingKind.Com, "] INetFwPolicy2")), "the firewall by declaration, like HNetCfg.FwPolicy2 by name");
        Assert.False(Combined.ChangesSecurity(report.One(FindingKind.Com, "] IMystery")), "an unknown interface");
        Assert.True(report.Combinations.Any(c => c.Rule == "security"), "the Together row for security settings");
    }

    [Test]
    public static void ByNameAndByDeclarationReadAlike()
    {
        const string byName = """
            using System;
            namespace App;
            internal static class ByName
            {
                public static void Go()
                {
                    var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                    dynamic policy = Activator.CreateInstance(type!)!;
                    policy.RestoreLocalFirewallDefaults();
                }
            }
            """;
        var named = Fixture.Scan(("ByName.cs", byName));
        var f = named.One(FindingKind.Com, "HNetCfg.FwPolicy2");
        Assert.True(f.OutsideChecks, "COM by name is outside C#'s checks too");
        Assert.True(Combined.ChangesSecurity(f), "security change");
        Assert.Equal(0, named.Metrics.ComTypes, "nothing declared");
    }
}
