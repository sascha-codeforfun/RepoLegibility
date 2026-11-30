using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>Calls that bypass C#'s checks without the unsafe keyword: Unsafe, MemoryMarshal, CollectionsMarshal, Marshal on a raw address, GC.</summary>
public static class UncheckedMemoryTests
{
    /// <summary>Every call the scan looks for, one per line, each in a method of its own so each is a finding.</summary>
    private static readonly string[] Calls =
    [
        "Unsafe.As<string>(o)",
        "Unsafe.As<int, uint>(ref i)",
        "Unsafe.AsRef<int>(in i)",
        "Unsafe.Add(ref i, 1)",
        "Unsafe.Subtract(ref i, 1)",
        "Unsafe.AddByteOffset(ref i, 4)",
        "Unsafe.Read<int>(p)",
        "Unsafe.ReadUnaligned<int>(ref b)",
        "Unsafe.Write(p, 1)",
        "Unsafe.WriteUnaligned(ref b, 1)",
        "Unsafe.Copy(p, ref i)",
        "Unsafe.CopyBlock(ref b, ref b, 4)",
        "Unsafe.CopyBlockUnaligned(ref b, ref b, 4)",
        "Unsafe.InitBlock(ref b, 0, 4)",
        "Unsafe.InitBlockUnaligned(ref b, 0, 4)",
        "Unsafe.SkipInit(out i)",
        "Unsafe.NullRef<int>()",
        "Unsafe.AsPointer(ref i)",
        "MemoryMarshal.CreateSpan(ref i, 100)",
        "MemoryMarshal.CreateReadOnlySpan(ref i, 100)",
        "MemoryMarshal.GetReference(span)",
        "MemoryMarshal.GetArrayDataReference(array)",
        "MemoryMarshal.Cast<byte, int>(span)",
        "MemoryMarshal.AsBytes(ints)",
        "MemoryMarshal.AsRef<int>(span)",
        "MemoryMarshal.Read<int>(span)",
        "MemoryMarshal.Write(span, in i)",
        "MemoryMarshal.TryRead(span, out i)",
        "MemoryMarshal.TryWrite(span, in i)",
        "Marshal.PtrToStringUni(address)",
        "Marshal.PtrToStructure<int>(address)",
        "Marshal.StructureToPtr(i, address, false)",
        "Marshal.Copy(address, array, 0, 4)",
        "Marshal.ReadInt32(address)",
        "Marshal.WriteByte(address, 1)",
        "CollectionsMarshal.AsSpan(list)",
        "CollectionsMarshal.GetValueRefOrAddDefault(map, 1, out _)",
        "CollectionsMarshal.GetValueRefOrNullRef(map, 1)",
        "CollectionsMarshal.SetCount(list, 100)",
        "GC.AllocateUninitializedArray<byte>(100)"
    ];

    private static string OneMethodEach() =>
        "using System.Runtime.CompilerServices;\nusing System.Runtime.InteropServices;\nnamespace App;\npublic static class Memory\n{\n"
        + string.Concat(Calls.Select((c, n) => $"    public static void M{n}() {{ var x = {c}; }}\n")) + "}\n";

    [Test]
    public static void EveryListedCallIsReportedAtItsLine()
    {
        var source = OneMethodEach();
        var report = Fixture.Scan(("Memory.cs", source));
        var found = report.Of(FindingKind.UncheckedMemory);
        Assert.Equal(Calls.Length, found.Count, "findings");
        for (int n = 0; n < Calls.Length; n++)
        {
            var api = Calls[n][..Calls[n].IndexOfAny(['<', '('])];
            int line = Fixture.LineOf(source, $"void M{n}()");
            var f = found.SingleOrDefault(x => x.Line == line) ?? throw new AssertionException($"{api}: no finding at line {line}");
            Assert.Contains(api, f.Target, api);
            Assert.Equal(Legibility.Clear, f.Legibility, api + " legibility");
            Assert.Equal(Scope.App, f.Scope, api + " scope");
            Assert.Equal(Direction.None, f.Direction, api + " direction");
            Assert.True(f.OutsideChecks, api + " is outside C#'s checks");
            Assert.True(f.Key.StartsWith("M-", StringComparison.Ordinal), api + " key " + f.Key);
        }
        Assert.Equal(Calls.Length, report.Metrics.UncheckedCalls, "calls counted");
        Assert.Equal(0, report.Of(FindingKind.NativeCode).Count, "no native code finding");
    }

    [Test]
    public static void SummariesSayWhichCheckIsGone()
    {
        var source = OneMethodEach();
        var found = Fixture.Scan(("Memory.cs", source)).Of(FindingKind.UncheckedMemory);
        string Summary(string call) => found.Single(f => f.Line == Fixture.LineOf(source, call)).Summary;
        Assert.Equal("Reinterprets memory without C#'s type check.", Summary("Unsafe.As<string>(o)"));
        Assert.Equal("Reinterprets memory without C#'s type check.", Summary("MemoryMarshal.Cast<byte, int>(span)"));
        Assert.Equal("Builds a span without C#'s bounds check.", Summary("MemoryMarshal.CreateSpan(ref i, 100)"));
        Assert.Equal("Reaches memory without C#'s bounds check.", Summary("Unsafe.Add(ref i, 1)"));
        Assert.Equal("Uses memory that wasn't cleared first.", Summary("GC.AllocateUninitializedArray"));
        Assert.Equal("Uses memory that wasn't cleared first.", Summary("CollectionsMarshal.SetCount"));
        Assert.Equal("Reaches into a collection's internal storage.", Summary("CollectionsMarshal.AsSpan(list)"));
    }

    [Test]
    public static void CallsInOneMethodAreOneFindingWithEveryLine()
    {
        const string source = """
            using System.Runtime.CompilerServices;
            using System.Runtime.InteropServices;
            namespace App;
            public static class Parser
            {
                public static int Parse(ReadOnlySpan<byte> data)
                {
                    var ints = MemoryMarshal.Cast<byte, int>(data);
                    ref int first = ref MemoryMarshal.GetReference(ints);
                    var more = MemoryMarshal.Cast<byte, long>(data);
                    return Unsafe.Add(ref first, 3);
                }

                public static int Other(object o) => Unsafe.As<string>(o).Length;
            }
            """;
        var report = Fixture.Scan(("Parser.cs", source));
        Assert.Equal(2, report.Of(FindingKind.UncheckedMemory).Count, "one finding per method");
        Assert.Equal(5, report.Metrics.UncheckedCalls, "the Facts count every call");
        var parse = report.One(FindingKind.UncheckedMemory, "MemoryMarshal.Cast");
        Assert.Equal(Fixture.LineOf(source, "MemoryMarshal.Cast<byte, int>"), parse.Line, "line of the first call");
        Assert.Equal("Works on memory without C#'s type and bounds checks: 4 calls in Parse.", parse.Summary);
        Assert.Equal("unchecked memory › MemoryMarshal.Cast, MemoryMarshal.GetReference, Unsafe.Add", parse.Target);
        var notes = string.Join("\n", parse.Notes);
        Assert.Contains("MemoryMarshal.Cast: ", notes);
        Assert.Contains("(lines 8, 10)", notes);
        Assert.Contains("Unsafe.Add: ", notes);
        Assert.Contains("(line 11)", notes);
    }

    [Test]
    public static void NamespaceQualifiedAndAliasedCallsCount()
    {
        const string source = """
            using U = System.Runtime.CompilerServices.Unsafe;
            namespace App;
            public static class Q
            {
                public static string A(object o) => System.Runtime.CompilerServices.Unsafe.As<string>(o);
                public static string B(object o) => global::System.Runtime.CompilerServices.Unsafe.As<string>(o);
                public static string C(object o) => U.As<string>(o);
                public static System.Span<int> D(ref int i) => System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref i, 9);
            }
            """;
        var found = Fixture.Scan(("Q.cs", source)).Of(FindingKind.UncheckedMemory);
        Assert.Equal(4, found.Count, "findings");
        Assert.Equal("5,6,7,8", string.Join(",", found.Select(f => f.Line).OrderBy(l => l)), "lines");
    }

    [Test]
    public static void UsingStaticIsReportedAsTheImportItself()
    {
        const string source = """
            using static System.Runtime.CompilerServices.Unsafe;
            namespace App;
            public static class S
            {
                public static string A(object o) => As<string>(o);
            }
            """;
        var f = Fixture.Scan(("S.cs", source)).One(FindingKind.UncheckedMemory, "imported by bare name");
        Assert.Equal(1, f.Line, "line");
        Assert.Equal(Legibility.Untraced, f.Legibility, "the calls themselves aren't listed");
    }

    [Test]
    public static void NamesInStringsAndCommentsAreNotReported()
    {
        const string source = """"
            namespace App;
            public static class Words
            {
                // Unsafe.As<string>(o) would be quicker here, and MemoryMarshal.Cast<byte, int>(span) too.
                /* CollectionsMarshal.AsSpan(list); GC.AllocateUninitializedArray<byte>(4); unsafe { } */
                public const string Help = "Never call Unsafe.As<T>(x) or MemoryMarshal.CreateSpan(ref x, n).";
                public const string More = @"Unsafe.Add(ref x, 1); unsafe { int* p; }";
                public const string Raw = """
                    [ComImport] interface IFoo { }  Unsafe.SkipInit(out x);  Marshal.GetObjectForIUnknown(p)
                    """;
                public static string Mix(int n) => $"Unsafe.Add(ref x, {n})";
            }
            """";
        var report = Fixture.Scan(("Words.cs", source));
        Assert.Empty(report.Findings.Where(f => f.OutsideChecks).Select(f => $"{f.Line} {f.Target}"), "findings outside C#'s checks");
        Assert.Equal(0, report.Metrics.UncheckedCalls, "calls");
        Assert.Equal(0, report.Metrics.ComTypes, "COM types");
        Assert.Equal(0, report.Metrics.UnsafeBlocks, "unsafe");
    }

    [Test]
    public static void TheReposOwnUnsafeAndMemoryMarshalAreNotReported()
    {
        const string source = """
            namespace App;
            public static class Unsafe
            {
                public static T As<T>(object o) => (T)o;
                public static int Add(int a, int b) => a + b;
            }
            public static class MemoryMarshal
            {
                public static int[] Cast<TFrom, TTo>(byte[] bytes) => new int[bytes.Length / 4];
            }
            public static class User
            {
                public static string A(object o) => Unsafe.As<string>(o);
                public static int B() => Unsafe.Add(1, 2);
                public static int[] C(byte[] b) => MemoryMarshal.Cast<byte, int>(b);
                // Spelled out from System, it is the base library's again.
                public static string D(object o) => System.Runtime.CompilerServices.Unsafe.As<string>(o);
            }
            """;
        var found = Fixture.Scan(("Own.cs", source)).Of(FindingKind.UncheckedMemory);
        Assert.Equal(1, found.Count, "only the call spelled out from System");
        Assert.Equal(Fixture.LineOf(source, "System.Runtime.CompilerServices.Unsafe.As"), found[0].Line, "line");
    }

    [Test]
    public static void LookAlikesAreNotReported()
    {
        const string source = """
            using System.Runtime.InteropServices;
            namespace App;
            public sealed class Options { public Options Unsafe => this; public int Add(int a) => a; }
            public static class Look
            {
                // stackalloc into a Span is bounds-checked: no unsafe keyword, nothing to report.
                public static int Stack() { System.Span<byte> buffer = stackalloc byte[16]; return buffer.Length; }
                // A member that happens to be called Unsafe isn't the class.
                public static int Member(Options o) => o.Unsafe.Add(1);
                // Marshal's own bookkeeping moves no data: sizes, allocating, freeing.
                public static int Size() => Marshal.SizeOf<int>();
                public static void Free(nint p) => Marshal.FreeCoTaskMem(p);
                // Checked, ordinary span work.
                public static int Sum(System.ReadOnlySpan<int> s) { int t = 0; foreach (var v in s) t += v; return t; }
                public static void Collect() => System.GC.Collect();
            }
            """;
        var report = Fixture.Scan(("Look.cs", source));
        Assert.Empty(report.Findings.Where(f => f.OutsideChecks).Select(f => $"{f.Line} {f.Target}"), "findings outside C#'s checks");
    }
}
