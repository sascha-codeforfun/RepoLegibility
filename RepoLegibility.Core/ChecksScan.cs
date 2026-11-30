using System.Text.RegularExpressions;

namespace RepoLegibility.Core;

/// <summary>
/// The places where C#'s protection ends without a [DllImport]: calls that turn the type and bounds
/// checks off from ordinary code (Unsafe, MemoryMarshal, CollectionsMarshal), code marked unsafe, and
/// COM declared in the source itself ([ComImport] and its kin). Like the P/Invoke scan, none of this
/// follows a value: it reads the masked text, so strings and comments don't count.
/// </summary>
public static class ChecksScan
{
    private static Finding Make(CodeFile file, int line, FindingKind kind, Scope scope, Legibility legibility,
        string call, string target, string summary, IEnumerable<string>? reasons = null, IEnumerable<string>? notes = null) => new()
        {
            Kind = kind,
            Scope = scope,
            Legibility = legibility,
            Origin = file.Origin,
            File = file.Path,
            Line = line,
            Call = call,
            Target = target,
            Summary = summary,
            Reasons = reasons?.ToList() ?? [],
            Notes = notes?.ToList() ?? [],
            Project = file.Project?.Name
        };

    /// <summary>
    /// One file's part of a scan. The source comes from a stranger's zip: a pattern that runs out of time on it
    /// (see <see cref="Analyzer.LimitPatternTime"/>) stops there, and the file is named among what wasn't covered.
    /// </summary>
    private static void Guarded(CodeFile file, string what, List<string>? skipped, Action scan)
    {
        try
        {
            scan();
        }
        catch (RegexMatchTimeoutException)
        {
            skipped?.Add($"{file.Path}: too complex to scan for {what} in time; read it yourself.");
        }
    }

    private static string Plural(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";

    private static string Lines(IEnumerable<int> lines)
    {
        var all = lines.Distinct().OrderBy(l => l).ToList();
        return (all.Count == 1 ? "line " : "lines ") + string.Join(", ", all);
    }

    /// <summary>
    /// Where the member around a position starts, to gather what one member does: the method, accessor or local
    /// function whose body holds it, or, outside any body (an expression-bodied member, a field's start value),
    /// the declaration it stands in.
    /// </summary>
    private static int MemberOf(CodeFile file, int position)
    {
        var (start, isType) = file.Member(position);
        return isType ? file.Masked.LastIndexOfAny([';', '{', '}'], Math.Max(0, Math.Min(position, file.Masked.Length) - 1)) + 1 : start;
    }

    /// <summary>Whether the repo declares a type of this name itself: then the name isn't the base library's.</summary>
    private static bool Declares(IReadOnlyList<CodeFile> code, string type) =>
        code.Any(f => Regex.IsMatch(f.Masked, @"\b(?:class|struct|record|interface|enum)\s+" + Regex.Escape(type) + @"\b"));

    // ---- calls that bypass the checks without unsafe ------------------------------------------

    /// <summary>Which check a call does without.</summary>
    private enum Family
    {
        /// <summary>Reinterprets: the type check is gone.</summary>
        Type,
        /// <summary>Reaches memory by reference or address: the bounds check is gone.</summary>
        Bounds,
        /// <summary>Memory nobody cleared.</summary>
        Uninitialised,
        /// <summary>A collection's own storage, handed out.</summary>
        Storage
    }

    private static readonly Dictionary<string, (Family Family, string What)> Apis = new(StringComparer.Ordinal)
    {
        ["Unsafe.As"] = (Family.Type, "treats an object or a reference as another type, with no check that it is one"),
        ["Unsafe.AsRef"] = (Family.Type, "turns a pointer or a read-only reference into a writable reference"),
        ["Unsafe.Unbox"] = (Family.Type, "hands out a writable reference into a boxed value"),
        ["Unsafe.BitCast"] = (Family.Type, "reads a value's bits as another type"),
        ["Unsafe.Read"] = (Family.Type, "reads a value of any type from an address"),
        ["Unsafe.ReadUnaligned"] = (Family.Type, "reads a value of any type from an address"),
        ["Unsafe.Write"] = (Family.Type, "writes a value of any type to an address"),
        ["Unsafe.WriteUnaligned"] = (Family.Type, "writes a value of any type to an address"),
        ["Unsafe.Add"] = (Family.Bounds, "moves a reference by a count, past the end of the object if the count says so"),
        ["Unsafe.Subtract"] = (Family.Bounds, "moves a reference back by a count, before the start of the object if the count says so"),
        ["Unsafe.AddByteOffset"] = (Family.Bounds, "moves a reference by a number of bytes, with no bounds"),
        ["Unsafe.SubtractByteOffset"] = (Family.Bounds, "moves a reference back by a number of bytes, with no bounds"),
        ["Unsafe.Copy"] = (Family.Bounds, "copies a value to or from an address"),
        ["Unsafe.CopyBlock"] = (Family.Bounds, "copies a number of bytes between two addresses, with no bounds"),
        ["Unsafe.CopyBlockUnaligned"] = (Family.Bounds, "copies a number of bytes between two addresses, with no bounds"),
        ["Unsafe.InitBlock"] = (Family.Bounds, "fills a number of bytes from an address on, with no bounds"),
        ["Unsafe.InitBlockUnaligned"] = (Family.Bounds, "fills a number of bytes from an address on, with no bounds"),
        ["Unsafe.AsPointer"] = (Family.Bounds, "turns a reference into a raw pointer the garbage collector doesn't follow"),
        ["Unsafe.NullRef"] = (Family.Bounds, "makes a reference to nothing; reading or writing through it crashes"),
        ["Unsafe.SkipInit"] = (Family.Uninitialised, "leaves a variable uninitialised"),
        ["MemoryMarshal.CreateSpan"] = (Family.Bounds, "builds a span of any length from one reference"),
        ["MemoryMarshal.CreateReadOnlySpan"] = (Family.Bounds, "builds a span of any length from one reference"),
        ["MemoryMarshal.GetReference"] = (Family.Bounds, "hands out a reference to a span's first element, without its length"),
        ["MemoryMarshal.GetArrayDataReference"] = (Family.Bounds, "hands out a reference to an array's first element, without its length"),
        ["MemoryMarshal.Cast"] = (Family.Type, "reads a span of one struct type as another; the length is still checked, layout and type are not"),
        ["MemoryMarshal.AsBytes"] = (Family.Type, "reads structs as raw bytes; the length is still checked, layout and type are not"),
        ["MemoryMarshal.AsRef"] = (Family.Type, "reads bytes as a struct, in place; the length is still checked, layout and type are not"),
        ["MemoryMarshal.Read"] = (Family.Type, "reads a struct from raw bytes; the length is still checked, layout and type are not"),
        ["MemoryMarshal.TryRead"] = (Family.Type, "reads a struct from raw bytes; the length is still checked, layout and type are not"),
        ["MemoryMarshal.Write"] = (Family.Type, "writes a struct as raw bytes; the length is still checked, layout and type are not"),
        ["MemoryMarshal.TryWrite"] = (Family.Type, "writes a struct as raw bytes; the length is still checked, layout and type are not"),
        ["CollectionsMarshal.AsSpan"] = (Family.Storage, "hands out a list's internal array; the span goes stale when the list changes"),
        ["CollectionsMarshal.GetValueRefOrAddDefault"] = (Family.Storage, "hands out a reference into a dictionary's internal storage"),
        ["CollectionsMarshal.GetValueRefOrNullRef"] = (Family.Storage, "hands out a reference into a dictionary's internal storage, or a reference to nothing"),
        ["CollectionsMarshal.SetCount"] = (Family.Uninitialised, "sets a list's count without clearing it, so old or uninitialised elements can show"),
        // Marshal on a raw address: what a native call handed back is read, or what it will be handed is written, with
        // nothing to say how much memory is there or what it holds. Allocating and freeing move no data and aren't listed.
        ["Marshal.PtrToStringUni"] = (Family.Bounds, "reads text from a raw address, up to the first zero it meets"),
        ["Marshal.PtrToStringAnsi"] = (Family.Bounds, "reads text from a raw address, up to the first zero it meets"),
        ["Marshal.PtrToStringAuto"] = (Family.Bounds, "reads text from a raw address, up to the first zero it meets"),
        ["Marshal.PtrToStringUTF8"] = (Family.Bounds, "reads text from a raw address, up to the first zero it meets"),
        ["Marshal.PtrToStringBSTR"] = (Family.Bounds, "reads text from a raw address, as long as the length stored in front of it says"),
        ["Marshal.PtrToStructure"] = (Family.Type, "reads a struct from a raw address"),
        ["Marshal.StructureToPtr"] = (Family.Type, "writes a struct to a raw address"),
        ["Marshal.Copy"] = (Family.Bounds, "copies between an array and a raw address, with no bounds on the address's side"),
        ["Marshal.ReadByte"] = (Family.Bounds, "reads a value from a raw address"),
        ["Marshal.ReadInt16"] = (Family.Bounds, "reads a value from a raw address"),
        ["Marshal.ReadInt32"] = (Family.Bounds, "reads a value from a raw address"),
        ["Marshal.ReadInt64"] = (Family.Bounds, "reads a value from a raw address"),
        ["Marshal.ReadIntPtr"] = (Family.Bounds, "reads a value from a raw address"),
        ["Marshal.WriteByte"] = (Family.Bounds, "writes a value to a raw address"),
        ["Marshal.WriteInt16"] = (Family.Bounds, "writes a value to a raw address"),
        ["Marshal.WriteInt32"] = (Family.Bounds, "writes a value to a raw address"),
        ["Marshal.WriteInt64"] = (Family.Bounds, "writes a value to a raw address"),
        ["Marshal.WriteIntPtr"] = (Family.Bounds, "writes a value to a raw address"),
        ["Marshal.UnsafeAddrOfPinnedArrayElement"] = (Family.Bounds, "turns an array element into a raw address"),
        ["GC.AllocateUninitializedArray"] = (Family.Uninitialised, "makes an array whose contents weren't cleared")
    };

    private const string Generics = @"(?:<(?:[^<>;(){}]|<(?:[^<>;(){}]|<[^<>;(){}]*>)*>)*>)?";

    // Unsafe.As<T>(…), System.Runtime.CompilerServices.Unsafe.As(…): the class with or without its namespace.
    // A name after a dot (settings.Unsafe.Add(…)) is somebody's member, not the class.
    private static readonly Regex Call = new(
        @"(?<![\w.])(?<ns>(?:global\s*::\s*)?(?:System\s*\.\s*)?(?:Runtime\s*\.\s*)?(?:CompilerServices|InteropServices)\s*\.\s*)?" +
        @"(?<c>Unsafe|MemoryMarshal|CollectionsMarshal|Marshal)\s*\.\s*(?<m>[A-Za-z_]\w*)\s*" + Generics + @"\s*\(",
        RegexOptions.Compiled);

    private static readonly Regex GcCall = new(
        @"(?<![\w.])(?<ns>(?:global\s*::\s*)?System\s*\.\s*)?(?<c>GC)\s*\.\s*(?<m>AllocateUninitializedArray)\s*" + Generics + @"\s*\(",
        RegexOptions.Compiled);

    private const string Classes =
        @"(?:global\s*::\s*)?System\s*\.\s*Runtime\s*\.\s*(?:CompilerServices\s*\.\s*(?<c>Unsafe)|InteropServices\s*\.\s*(?<c>MemoryMarshal|CollectionsMarshal))";

    // using U = System.Runtime.CompilerServices.Unsafe;
    private static readonly Regex Alias = new(@"\b(?<g>global\s+)?using\s+(?<a>[A-Za-z_]\w*)\s*=\s*" + Classes + @"\s*;", RegexOptions.Compiled);

    // using static System.Runtime.CompilerServices.Unsafe;
    private static readonly Regex Static = new(@"\b(?:global\s+)?using\s+static\s+" + Classes + @"\s*;", RegexOptions.Compiled);

    private sealed record Hit(CodeFile File, int Index, string Api, Family Family, string What);

    /// <summary>
    /// Calls that bypass C#'s type or bounds checks from ordinary code, one finding per method (or per
    /// type, for field initializers), each call listed with its line. <paramref name="calls"/> counts
    /// the calls themselves, for the Facts.
    /// </summary>
    public static List<Finding> Unchecked(IReadOnlyList<CodeFile> code, out int calls, List<string>? skipped = null)
    {
        // A class of the repo's own called Unsafe or MemoryMarshal: the bare name means that one.
        var own = new[] { "Unsafe", "MemoryMarshal", "CollectionsMarshal", "Marshal", "GC" }.Where(t => Declares(code, t)).ToHashSet(StringComparer.Ordinal);
        // A global alias holds for its whole project; taken for the whole repo here.
        var globalAliases = code.SelectMany(f => Alias.Matches(f.Masked).Where(m => m.Groups["g"].Success)
            .Select(m => (Name: m.Groups["a"].Value, Class: m.Groups["c"].Value))).Distinct().ToList();

        var hits = new List<Hit>();
        var found = new List<Finding>();
        foreach (var file in code) Guarded(file, "calls that bypass C#'s checks", skipped, () =>
        {
            void Add(int index, string type, string method)
            {
                if (Apis.TryGetValue(type + "." + method, out var api)) hits.Add(new Hit(file, index, type + "." + method, api.Family, api.What));
            }

            foreach (Match m in Call.Matches(file.Masked).Concat(GcCall.Matches(file.Masked)))
            {
                if (!m.Groups["ns"].Success && own.Contains(m.Groups["c"].Value)) continue;
                Add(m.Index, m.Groups["c"].Value, m.Groups["m"].Value);
            }

            var aliases = Alias.Matches(file.Masked).Select(m => (Name: m.Groups["a"].Value, Class: m.Groups["c"].Value)).Concat(globalAliases).Distinct();
            foreach (var (name, type) in aliases)
                foreach (Match m in Regex.Matches(file.Masked, @"(?<![\w.])" + Regex.Escape(name) + @"\s*\.\s*(?<m>[A-Za-z_]\w*)\s*" + Generics + @"\s*\("))
                    Add(m.Index, type, m.Groups["m"].Value);

            // Imported by bare name: As(…), Add(…) can't be told from the repo's own methods, so the import itself is the finding.
            foreach (Match m in Static.Matches(file.Masked))
            {
                var type = m.Groups["c"].Value;
                found.Add(Make(file, file.LineOf(m.Index), FindingKind.UncheckedMemory, Scope.App, Legibility.Untraced,
                    "using static " + type, "unchecked memory › " + type + " (imported by bare name)",
                    $"Imports {type}'s methods by bare name, so its calls aren't listed one by one.",
                    [$"With this import the calls are written without the class name (As(…), Add(…)), which the scan can't tell from the repo's own methods: read this file for them."]));
            }
        });
        calls = hits.Count;

        foreach (var group in hits.GroupBy(h => (h.File, Start: MemberOf(h.File, h.Index))).OrderBy(g => g.Key.File.Path, StringComparer.Ordinal).ThenBy(g => g.Key.Start))
        {
            var all = group.OrderBy(h => h.Index).ToList();
            var first = all[0];
            var file = first.File;
            var apis = all.Select(h => h.Api).Distinct().ToList();
            var families = all.Select(h => h.Family).Distinct().ToList();
            var where = MethodLocator.Enclosing(file.Masked, first.Index) ?? file.TypeAt(first.Index);

            string summary = families.Count == 1
                ? families[0] switch
                {
                    Family.Type => "Reinterprets memory without C#'s type check.",
                    Family.Bounds => apis.All(a => a.StartsWith("MemoryMarshal.Create", StringComparison.Ordinal))
                        ? "Builds a span without C#'s bounds check."
                        : "Reaches memory without C#'s bounds check.",
                    Family.Uninitialised => "Uses memory that wasn't cleared first.",
                    _ => "Reaches into a collection's internal storage."
                }
                : families.Contains(Family.Type) && families.Contains(Family.Bounds)
                    ? "Works on memory without C#'s type and bounds checks."
                    : "Works on memory outside C#'s checks.";
            if (all.Count > 1) summary = summary[..^1] + $": {all.Count} calls{(where is null ? "" : " in " + where)}.";

            var notes = apis.Select(a => $"{a}: {all.First(h => h.Api == a).What} ({Lines(all.Where(h => h.Api == a).Select(h => file.LineOf(h.Index)))}).").ToList();
            found.Add(Make(file, file.LineOf(first.Index), FindingKind.UncheckedMemory, Scope.App, Legibility.Clear,
                "unchecked calls", "unchecked memory › " + Tracer.Clip(string.Join(", ", apis), 100), summary, null, notes));
        }
        return found;
    }

    // ---- code marked unsafe -------------------------------------------------------------------

    private static readonly Regex Keyword = new(@"\bunsafe\b", RegexOptions.Compiled);
    private static readonly Regex TypeWord = new(@"\b(?:class|struct|record|interface)\s+(?<n>[A-Za-z_]\w*)", RegexOptions.Compiled);
    // byte* p = …, (byte*)x, p->Field: a type and its star written together, a cast to a pointer, or a member reached through one.
    private static readonly Regex Pointer = new(@"[\w>\]]\*+\s+[A-Za-z_]\w*\s*[=;,)]|\(\s*[\w.]+\s*\*+\s*\)|->", RegexOptions.Compiled);

    private sealed record Region(CodeFile File, int Keyword, int End, bool WholeType, string? Name);

    /// <summary>
    /// Code marked unsafe, one finding per method (its unsafe blocks together), per member declared
    /// unsafe, or per type declared unsafe as a whole. The summary says what is in it, where the source shows it.
    /// </summary>
    public static List<Finding> UnsafeCode(IReadOnlyList<CodeFile> code, List<string>? skipped = null)
    {
        var found = new List<Finding>();
        foreach (var file in code) Guarded(file, "unsafe code", skipped, () =>
        {
            var regions = new List<Region>();
            foreach (Match m in Keyword.Matches(file.Masked))
            {
                // Inside a type or member already marked unsafe: the same code, not a second finding.
                if (regions.Any(r => m.Index > r.Keyword && m.Index <= r.End)) continue;
                int after = m.Index + m.Length;
                int next = after;
                while (next < file.Masked.Length && char.IsWhiteSpace(file.Masked[next])) next++;
                if (next >= file.Masked.Length) continue;

                if (file.Masked[next] == '{')
                {
                    // unsafe { … }: a block inside a member.
                    int close = file.MatchingBrace(next);
                    regions.Add(new Region(file, m.Index, close < 0 ? file.Masked.Length : close, false, null));
                    continue;
                }

                // A modifier: the declaration runs to its body's closing brace, or to its ';'.
                int depth = 0, stop = -1;
                for (int i = after; i < file.Masked.Length && i < after + 6000; i++)
                {
                    char c = file.Masked[i];
                    if (c is '(' or '[') depth++;
                    else if (c is ')' or ']') depth--;
                    else if (depth == 0 && c is '{' or ';') { stop = i; break; }
                }
                if (stop < 0) continue;
                var header = file.Masked[after..stop];
                int end = file.Masked[stop] == '{' && file.MatchingBrace(stop) is var b and >= 0 ? b : stop;
                if (TypeWord.Match(header) is { Success: true } t && !header.Contains('('))
                    regions.Add(new Region(file, m.Index, end, true, t.Groups["n"].Value));
                else
                    regions.Add(new Region(file, m.Index, end, false,
                        Regex.Matches(header, @"(?<n>[A-Za-z_]\w*)\s*(?:<[^<>]*>)?\s*\(").Select(x => x.Groups["n"].Value).FirstOrDefault(n => n != "delegate")
                        ?? Regex.Match(header.TrimEnd(), @"(?<n>[A-Za-z_]\w*)\s*(?:=[^=].*)?$", RegexOptions.Singleline).Groups["n"].Value));
            }

            // Blocks in one method read as one finding; a member or type declared unsafe is its own.
            foreach (var group in regions.GroupBy(r => r.Name is null ? MemberOf(file, r.Keyword) : -1 - r.Keyword).OrderBy(g => g.Min(r => r.Keyword)))
            {
                var all = group.OrderBy(r => r.Keyword).ToList();
                var first = all[0];
                var text = string.Join("\n", all.Select(r => file.Masked[r.Keyword..Math.Min(file.Masked.Length, r.End + 1)]));
                var name = first.Name is { Length: > 0 } n ? n : MethodLocator.Enclosing(file.Masked, first.Keyword) ?? file.TypeAt(first.Keyword) ?? "";

                var parts = new List<string>();
                if (Pointer.IsMatch(text)) parts.Add("raw pointers");
                if (Regex.IsMatch(text, @"\bfixed\s*\(")) parts.Add("pinned memory (fixed)");
                if (Regex.IsMatch(text, @"\bstackalloc\b")) parts.Add("stack memory (stackalloc)");
                bool functionPointer = Regex.IsMatch(text, @"\bdelegate\s*\*");
                if (functionPointer) parts.Add("function pointers (delegate*)");
                var uses = parts.Count == 0 ? "" : parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];

                string summary = first.WholeType
                    ? $"The whole type {name} is marked unsafe: C#'s memory checks are off in it" + (uses.Length > 0 ? $"; it uses {uses}." : ".")
                    : uses.Length > 0 ? $"Unsafe code: uses {uses}." : "Unsafe code: C#'s memory checks are off here.";
                var notes = new List<string>();
                if (all.Count > 1) notes.Add($"{all.Count} unsafe blocks in this method ({Lines(all.Select(r => file.LineOf(r.Keyword)))}).");
                if (Regex.IsMatch(text, @"\bdelegate\s*\*\s*unmanaged\b"))
                    notes.Add("Calls native code through a function pointer (delegate* unmanaged): the way into native code without a [DllImport].");
                else if (functionPointer)
                    notes.Add("A function pointer runs whatever address it holds; where that address comes from is for the reader to check.");

                found.Add(Make(file, file.LineOf(first.Keyword), FindingKind.UncheckedMemory, Scope.App, Legibility.Clear,
                    "unsafe", "unsafe code › " + (name.Length > 0 ? name : file.Path), summary, null, notes));
            }
        });
        return found;
    }

    // ---- COM declared in the source -----------------------------------------------------------

    /// <param name="ProgId">The name the same component has when it's looked up with Type.GetTypeFromProgID, where it has one.</param>
    private sealed record Component(string What, string? ProgId = null, Scope? Scope = null, string? Note = null);

    private static readonly Component Firewall = new("Windows Firewall", "HNetCfg.FwPolicy2", Scope.Admin);
    private static readonly Component Scheduler = new("Task Scheduler", "Schedule.Service", Scope.Admin, "Scheduled tasks can start programs later and as other accounts.");
    private static readonly Component ShellLink = new("shortcut files (.lnk)", null, null, "A shortcut names a program and its arguments: what runs when it's opened.");
    private static readonly Component FileOperation = new("Explorer's copy, move and delete (IFileOperation)", null, null, "Copies, moves and deletes files the way Explorer does, recycle bin and elevation prompt included.");
    private static readonly Component FileDialog = new("Windows' file dialog");
    private static readonly Component SpellCheck = new("Windows' spell checker");
    private static readonly Component PersistFile = new("a COM object saved to or loaded from a file (IPersistFile)");

    /// <summary>
    /// GUIDs Windows documents (netfw.h, taskschd.h, shobjidl_core.h, objidl.h, spellcheck.h), interface and class.
    /// A short list on purpose: only what is common and checked against the headers.
    /// </summary>
    private static readonly Dictionary<string, Component> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["98325047-C671-4174-8D81-DEFCD3F03186"] = Firewall,       // INetFwPolicy2
        ["E2B3C97F-6AE1-41AC-817A-F6F92166D7DD"] = Firewall,       // NetFwPolicy2 (HNetCfg.FwPolicy2)
        ["2FABA4C7-4DA9-4013-9697-20CC3FD40F85"] = Scheduler,      // ITaskService
        ["0F87369F-A4E5-4CFC-BD3E-73E6154572DD"] = Scheduler,      // TaskScheduler (Schedule.Service)
        ["000214F9-0000-0000-C000-000000000046"] = ShellLink,      // IShellLinkW
        ["00021401-0000-0000-C000-000000000046"] = ShellLink,      // ShellLink
        ["0000010B-0000-0000-C000-000000000046"] = PersistFile,    // IPersistFile
        ["947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"] = FileOperation,  // IFileOperation
        ["3AD05575-8857-4850-9277-11B85BDB8E09"] = FileOperation,  // FileOperation
        ["42F85136-DB7E-439C-85F1-E4075D135FC8"] = FileDialog,     // IFileDialog
        ["D57C7288-D4AD-4768-BE02-9D969532D960"] = FileDialog,     // IFileOpenDialog
        ["DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"] = FileDialog,     // FileOpenDialog
        ["B6FD0B71-E2BC-4653-8D05-F197E412770B"] = SpellCheck,     // ISpellChecker
        ["E7ED1C71-87F7-4378-A840-C9200DACEE47"] = SpellCheck,     // ISpellChecker2
        ["8E018A9D-2415-4677-BF08-794EA61F94BB"] = SpellCheck,     // ISpellCheckerFactory
        ["7AB36653-1796-484B-BDFA-E74F1DB7C1DC"] = SpellCheck,     // SpellCheckerFactory
        ["803E3BD4-2828-4410-8290-418D1D73C762"] = SpellCheck,     // IEnumSpellingError
        ["B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"] = SpellCheck      // ISpellingError
    };

    private static readonly Regex TypeDeclaration = new(@"\b(?<k>class|struct|interface|record)\s+(?<n>[A-Za-z_]\w*)", RegexOptions.Compiled);
    private static readonly Regex ComAttribute = new(@"\b(?<a>ComImport|GeneratedComInterface|GeneratedComClass)(?:Attribute)?\b", RegexOptions.Compiled);
    private static readonly Regex GuidAttribute = new(
        @"\bGuid(?:Attribute)?\s*\(\s*@?""\{?(?<g>[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})\}?""", RegexOptions.Compiled);
    private static readonly Regex CoClassAttribute = new(@"\bCoClass(?:Attribute)?\s*\(\s*typeof\s*\(\s*(?<t>[\w.]+)\s*\)", RegexOptions.Compiled);
    private static readonly Regex Wrappers = new(@"\bclass\s+(?<n>[A-Za-z_]\w*)\s*(?:<[^<>{};]*>)?\s*:[^{;]*\bComWrappers\b", RegexOptions.Compiled);
    private static readonly Regex MarshalCall = new(
        @"(?<![\w.])(?:(?:global\s*::\s*)?System\s*\.\s*Runtime\s*\.\s*InteropServices\s*\.\s*)?Marshal\s*\.\s*" +
        @"(?<m>GetObjectForIUnknown|GetTypedObjectForIUnknown|GetUniqueObjectForIUnknown|GetIUnknownForObject|GetComInterfaceForObject|QueryInterface)\s*" + Generics + @"\s*\(",
        RegexOptions.Compiled);

    /// <summary>
    /// COM by declaration: one finding per interface or class the source declares for COM, and one per
    /// call of the hand-written plumbing. <paramref name="types"/> counts the declared types, for the Facts.
    /// </summary>
    public static List<Finding> DeclaredCom(IReadOnlyList<CodeFile> code, bool elevated, out int types, List<string>? skipped = null)
    {
        var found = new List<Finding>();
        var usual = elevated ? Scope.Admin : Scope.User;
        int declared = 0;
        foreach (var file in code) Guarded(file, "COM declarations", skipped, () =>
        {
            foreach (Match m in TypeDeclaration.Matches(file.Masked))
            {
                // The attributes stand between the last ; { } and the type's keyword.
                int start = file.Masked.LastIndexOfAny([';', '{', '}'], Math.Max(0, m.Index - 1)) + 1;
                var header = file.Masked[start..m.Index];
                if (!header.Contains('[') || ComAttribute.Match(header) is not { Success: true } attribute) continue;
                declared++;

                var name = m.Groups["n"].Value;
                bool isInterface = m.Groups["k"].Value == "interface";
                var how = attribute.Groups["a"].Value;
                var written = file.Text[start..m.Index];
                var guid = GuidAttribute.Match(written) is { Success: true } g ? g.Groups["g"].Value.ToUpperInvariant() : null;
                var known = guid is not null && Known.TryGetValue(guid, out var k) ? k : null;
                var coClass = CoClassAttribute.Match(written) is { Success: true } c ? c.Groups["t"].Value : null;
                int line = file.LineOf(attribute.Index + start);

                // Declared isn't used: the name anywhere beyond its own declarations.
                var word = new Regex(@"\b" + Regex.Escape(name) + @"\b");
                var declaration = new Regex(@"\b(?:class|struct|interface|record)\s+" + Regex.Escape(name) + @"\b");
                bool used = code.Sum(f => word.Matches(f.Masked).Count) > code.Sum(f => declaration.Matches(f.Masked).Count);
                bool created = !isInterface && code.Any(f => Regex.IsMatch(f.Masked, @"\bnew\s+(?:[\w.]+\.)?" + Regex.Escape(name) + @"\s*[({]"));

                var notes = new List<string>();
                if (known?.Note is { } note) notes.Add(note);
                if (coClass is not null) notes.Add($"[CoClass(typeof({coClass}))]: \"new {name}()\" creates the COM object {coClass}.");

                // A .NET class handed out to COM callers: nothing foreign comes in, so nothing to look up.
                if (how == "GeneratedComClass")
                {
                    found.Add(Make(file, line, FindingKind.Com, usual, Legibility.Clear, "[GeneratedComClass] " + name, name + " (the app's own class)",
                        $"Offers the app's own class {name} to COM callers.", null, notes));
                    continue;
                }

                string id = guid is null ? "" : " {" + guid + "}";
                // The kind already says COM: the target is the type, and the component where its GUID is known.
                string target = known is null ? name + id
                    : known.What + (known.ProgId is null ? "" : " (" + known.ProgId + ")") + " › " + name + id;
                string kindWord = isInterface ? "interface" : "class";
                string summary = !used
                    ? $"Declares the COM {kindWord} {name}{(known is null ? "" : " of " + known.What)}; not used in this source."
                    : created ? $"Creates the COM object {name}{(known is null ? "" : ": " + known.What)}."
                    : known is not null ? $"Drives {known.What} through COM ({kindWord} {name}, declared here)."
                    : $"Declares the COM {kindWord} {name} and uses it.";
                var (legibility, reasons) = known is not null ? (Legibility.Clear, new List<string>())
                    : guid is not null ? (Legibility.PartlyClear, ["A GUID doesn't say which program it is; look it up in the registry (HKEY_CLASSES_ROOT\\Interface or \\CLSID)."])
                    : (Legibility.PartlyClear, new List<string> { "The declaration doesn't spell its GUID out here, so the source doesn't say which component it is." });

                var finding = Make(file, line, FindingKind.Com, known?.Scope ?? usual, legibility, "[" + how + "] " + name, target, summary, reasons, notes);
                finding.Unused = !used;
                found.Add(finding);
            }

            foreach (Match m in Wrappers.Matches(file.Masked))
            {
                var name = m.Groups["n"].Value;
                found.Add(Make(file, file.LineOf(m.Index), FindingKind.Com, usual, Legibility.Clear, "ComWrappers " + name, "ComWrappers (" + name + ")",
                    $"Hand-written COM plumbing: {name} wraps COM objects itself (ComWrappers)."));
            }

            foreach (Match m in MarshalCall.Matches(file.Masked))
            {
                var method = m.Groups["m"].Value;
                found.Add(method switch
                {
                    "GetIUnknownForObject" or "GetComInterfaceForObject" => Make(file, file.LineOf(m.Index), FindingKind.Com, usual, Legibility.Clear, "Marshal." + method,
                        "a .NET object handed out as a COM pointer", "Hands a .NET object out as a COM pointer."),
                    "QueryInterface" => Make(file, file.LineOf(m.Index), FindingKind.Com, usual, Legibility.Opaque, "Marshal." + method,
                        "a COM interface asked for by GUID", "Asks a COM object for another of its interfaces.",
                        ["Which component is behind the pointer, and which interface it's asked for, is known only at run time."]),
                    _ => Make(file, file.LineOf(m.Index), FindingKind.Com, usual, Legibility.Opaque, "Marshal." + method,
                        "a COM object behind a pointer", "Takes a COM object from a raw pointer.",
                        ["Which component is behind the pointer is known only at run time."])
                });
            }
        });
        types = declared;
        return found;
    }

    // ---- the Overview's answer ----------------------------------------------------------------

    public const string Question = "Does it step outside C#'s safety checks?";

    /// <summary>
    /// What the shipped app does outside C#'s checks, in plain words: native libraries, COM components,
    /// unchecked memory. Empty when it does none of it.
    /// </summary>
    public static string Words(IReadOnlyList<Finding> outside)
    {
        var parts = new List<string>();
        var libraries = outside.Where(f => f.Kind == FindingKind.NativeCode && f.Call.StartsWith("[DllImport]", StringComparison.Ordinal)).ToList();
        if (libraries.Count > 0)
        {
            var names = libraries.Select(f => f.Target.Split('›')[0].Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            bool looksOnly = libraries.All(f => f.Notes.Contains("Window appearance only."));
            parts.Add($"it calls into {names.Count} native librar{(names.Count == 1 ? "y" : "ies")} ({Some(names)})"
                      + (looksOnly ? ", for the window's appearance only" : ""));
        }
        var otherNative = outside.Count(f => f.Kind == FindingKind.NativeCode && !f.Call.StartsWith("[DllImport]", StringComparison.Ordinal));
        if (otherNative > 0) parts.Add($"it loads or calls native code in {Plural(otherNative, libraries.Count > 0 ? "more place" : "place")}");
        var com = outside.Where(f => f.Kind == FindingKind.Com).ToList();
        if (com.Count > 0)
        {
            // Components with a name first, then the interfaces nobody can name, then what only a pointer stands for.
            var names = com.Select(ComName).OrderBy(n => n.Rank).Select(n => n.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            parts.Add($"it uses Windows components through COM in {Plural(com.Count, "place")} ({Some(names)})");
        }
        var memory = outside.Count(f => f.Kind == FindingKind.UncheckedMemory);
        if (memory > 0) parts.Add($"it works on memory without C#'s type or bounds checks in {Plural(memory, "place")}");
        return string.Join("; ", parts);
    }

    /// <summary>What a COM finding is called in a sentence, and how well that names it: a component, an interface, a pointer.</summary>
    private static (string Name, int Rank) ComName(Finding f)
    {
        var pieces = f.Target.Split('›');
        var head = pieces[0].Trim();
        if (pieces.Length == 1 && Regex.IsMatch(head, @"^an? ")) return (head, 2);
        // A type the source declares, with a GUID nobody can name: its own name is all there is.
        if (pieces.Length == 1 && (f.Call.StartsWith('[') || f.Call.StartsWith("ComWrappers", StringComparison.Ordinal)))
            return (Regex.Replace(head, @"\s*\{[0-9A-Fa-f-]{36}\}$", ""), 1);
        return (Regex.Replace(head, @"\s*\([A-Za-z]\w*\.[A-Za-z][\w.]*\)$", ""), 0);
    }

    /// <summary>
    /// What the source declares outside C#'s checks but doesn't use, named: the libraries and components.
    /// "2 native libraries and Windows Firewall" would read well but can't be kept short; a list can.
    /// </summary>
    public static string DeclaredWords(IReadOnlyList<Finding> declared) =>
        Some(declared.Select(f => f.Kind == FindingKind.Com ? ComName(f).Name : f.Target.Split('›')[0].Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList());

    private static string Some(List<string> names) =>
        string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" and {names.Count - 3} more" : "");

    /// <summary>What follows the list: not a verdict, a reason to read.</summary>
    public const string CarefulLook =
        "None of that is wrong in itself, and some of it can't be avoided; these are the passages to read carefully, because C# no longer checks them.";
}
