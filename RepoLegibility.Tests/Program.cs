using System.Diagnostics;
using System.Reflection;
using RepoLegibility.Core;

namespace RepoLegibility.Tests;

/// <summary>Marks a public static parameterless method as a test.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute
{
}

public sealed class AssertionException(string message) : Exception(message);

public static class Assert
{
    public static void True(bool condition, string message = "expected true")
    {
        if (!condition) throw new AssertionException(message);
    }

    public static void False(bool condition, string message = "expected false") => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string? what = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new AssertionException($"{what ?? "value"}: expected «{expected}», got «{actual}»");
    }

    public static void Contains(string part, string whole, string? what = null)
    {
        if (!whole.Contains(part, StringComparison.Ordinal))
            throw new AssertionException($"{what ?? "text"}: «{part}» not found in «{whole}»");
    }

    public static void Lacks(string part, string whole, string? what = null)
    {
        if (whole.Contains(part, StringComparison.Ordinal))
            throw new AssertionException($"{what ?? "text"}: «{part}» found, but must not be there");
    }

    public static void Empty<T>(IEnumerable<T> items, string what)
    {
        var list = items.ToList();
        if (list.Count > 0) throw new AssertionException(what + ":\n  " + string.Join("\n  ", list));
    }
}

/// <summary>
/// Runs every [Test] method in this assembly and prints what failed. The exit code is the number of
/// failures, so a build script can stop on it. A word on the command line runs only the tests whose
/// name contains it: dotnet run --project RepoLegibility.Tests -- Com
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Analyzer.LimitPatternTime();
        var filter = args.FirstOrDefault(a => !a.StartsWith('-'));
        var tests = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null && m.GetParameters().Length == 0)
            .Where(m => filter is null || (m.DeclaringType!.Name + "." + m.Name).Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.DeclaringType!.Name, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();

        var clock = Stopwatch.StartNew();
        int failed = 0;
        foreach (var test in tests)
        {
            var name = test.DeclaringType!.Name + "." + test.Name;
            try
            {
                test.Invoke(null, null);
            }
            catch (TargetInvocationException ex)
            {
                failed++;
                var inner = ex.InnerException ?? ex;
                Console.WriteLine("FAILED " + name);
                Console.WriteLine("  " + (inner is AssertionException ? inner.Message : inner.ToString()).Replace("\n", "\n  "));
            }
        }

        Console.WriteLine($"{tests.Count - failed} of {tests.Count} tests passed in {clock.Elapsed.TotalSeconds:0.0} s.");
        return failed;
    }
}
