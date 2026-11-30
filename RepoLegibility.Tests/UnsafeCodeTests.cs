using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>Code marked unsafe: a block, a member, a whole type.</summary>
public static class UnsafeCodeTests
{
    private const string Source = """
        namespace App;
        public static class Blocks
        {
            public static int TwoBlocks(byte[] data)
            {
                int total = 0;
                unsafe
                {
                    fixed (byte* p = data) { total += *p; }
                }
                total++;
                unsafe
                {
                    int* q = stackalloc int[4];
                    total += q[0];
                }
                return total;
            }

            public static unsafe int Marked(int* p) => *p;

            private static unsafe void Calls(nint address)
            {
                var f = (delegate* unmanaged[Cdecl]<int, int>)address;
                f(1);
            }

            public static int Clean(int a) => a * 2;
        }

        public unsafe struct Raw
        {
            public byte* Start;
            public unsafe int Length() { return 0; }
            public void Fill() { unsafe { *Start = 0; } }
        }
        """;

    [Test]
    public static void BlocksInOneMethodAreOneFinding()
    {
        var report = Fixture.Scan(("Blocks.cs", Source));
        var f = report.One(FindingKind.UncheckedMemory, "unsafe code › TwoBlocks");
        Assert.Equal(Fixture.LineOf(Source, "        unsafe"), f.Line, "line of the first block");
        Assert.Equal("Unsafe code: uses raw pointers, pinned memory (fixed) and stack memory (stackalloc).", f.Summary);
        Assert.Contains("2 unsafe blocks in this method (lines 7, 12).", string.Join("\n", f.Notes));
        Assert.Equal(Legibility.Clear, f.Legibility, "legibility");
        Assert.Equal(Scope.App, f.Scope, "scope");
        Assert.True(f.OutsideChecks, "outside C#'s checks");
    }

    [Test]
    public static void AMemberMarkedUnsafeIsOneFinding()
    {
        var report = Fixture.Scan(("Blocks.cs", Source));
        var f = report.One(FindingKind.UncheckedMemory, "unsafe code › Marked");
        Assert.Equal(Fixture.LineOf(Source, "int Marked("), f.Line, "line");
    }

    [Test]
    public static void AnUnmanagedFunctionPointerIsNamedAsNativeCode()
    {
        var report = Fixture.Scan(("Blocks.cs", Source));
        var f = report.One(FindingKind.UncheckedMemory, "unsafe code › Calls");
        Assert.Contains("function pointers (delegate*)", f.Summary);
        Assert.Contains("delegate* unmanaged", string.Join("\n", f.Notes));
    }

    [Test]
    public static void ATypeMarkedUnsafeIsOneFindingForAllOfIt()
    {
        var report = Fixture.Scan(("Blocks.cs", Source));
        var f = report.One(FindingKind.UncheckedMemory, "unsafe code › Raw");
        Assert.Equal(Fixture.LineOf(Source, "unsafe struct Raw"), f.Line, "line");
        Assert.Contains("The whole type Raw is marked unsafe", f.Summary);
        // The unsafe member and the unsafe block inside it are that same code, not two more findings.
        Assert.Equal(4, report.Of(FindingKind.UncheckedMemory).Count, "TwoBlocks, Marked, Calls, Raw");
        Assert.Equal(7, report.Metrics.UnsafeBlocks, "the Facts still count every unsafe keyword");
    }
}
