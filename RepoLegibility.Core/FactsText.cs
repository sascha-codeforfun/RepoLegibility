using System.Globalization;

namespace RepoLegibility.Core;

/// <summary>
/// The Facts in plain words, shared by the window and the PDF: one sentence on top, then rows that say
/// something (rows that would only say "none" or "0" are left out), each group answering one question.
/// </summary>
public static class FactsText
{
    /// <summary>"About 101,000 lines of C# in 3 projects, 40 % of them tests. A careful review takes …".</summary>
    public static string Headline(ScanReport r)
    {
        var m = r.Metrics;
        if (m.Sloc == 0) return Lang.T("No C# in this repo.", "Kein C# in diesem Repo.");
        int testShare = (int)Math.Round(100.0 * m.TestSloc / m.Sloc);
        if (Lang.German)
        {
            var zeilen = m.Sloc < 1000 ? $"{m.Sloc:N0} Zeilen C#" : $"Etwa {Round(m.Sloc):N0} Zeilen C#";
            var projekte = r.Projects.Count switch { 0 => "", 1 => " in 1 Projekt", var n => $" in {n} Projekten" };
            var anteil = m.TestSloc == 0 ? ", keine davon Tests" : testShare >= 1 ? $", {testShare} % davon Tests" : ", wenige davon Tests";
            return $"{zeilen}{projekte}{anteil}. Eine sorgfältige Durchsicht dauert {Reading(m.ReviewHours.Low, m.ReviewHours.High)}.";
        }
        var lines = m.Sloc < 1000 ? $"{m.Sloc:N0} lines of C#" : $"About {Round(m.Sloc):N0} lines of C#";
        var projects = r.Projects.Count switch { 0 => "", 1 => " in 1 project", var n => $" in {n} projects" };
        var tests = m.TestSloc == 0 ? ", none of them tests" : testShare >= 1 ? $", {testShare} % of them tests" : ", a few of them tests";
        return $"{lines}{projects}{tests}. A careful review takes {Reading(m.ReviewHours.Low, m.ReviewHours.High)}.";
    }

    /// <summary>Hours a reader can picture: minutes, hours, days or weeks of full-time reading, the hours in brackets.</summary>
    /// <summary>A size as the report writes it: 537.3 KB, or 537,3 KB in a German report.</summary>
    public static string Bytes(long bytes) => Lang.German ? AiExport.Size(bytes).Replace('.', ',') : AiExport.Size(bytes);

    public static string Reading(double low, double high)
    {
        string Hours(double h) => AiExport.Hours(h).Replace(" h", "", StringComparison.Ordinal).Replace('.', Lang.German ? ',' : '.');
        if (Lang.German)
        {
            if (high < 1) return $"etwa {AiExport.Hours(high)}";
            if (high <= 16) return $"{Hours(low)} bis {Hours(high)} Stunden";
            if (high <= 80) return $"ungefähr {Days(low)} bis {Days(high)} volle Lesetage ({Hours(low)} bis {Hours(high)} Stunden)";
            return $"ungefähr {Weeks(low)} bis {Weeks(high)} volle Lesewochen ({Hours(low)} bis {Hours(high)} Stunden)";
        }
        if (high < 1) return $"about {AiExport.Hours(high)}";
        if (high <= 16) return $"{Hours(low)} to {Hours(high)} hours";
        if (high <= 80) return $"roughly {Days(low)} to {Days(high)} days of full-time reading ({Hours(low)} to {Hours(high)} hours)";
        return $"roughly {Weeks(low)} to {Weeks(high)} weeks of full-time reading ({Hours(low)} to {Hours(high)} hours)";
    }

    private static string Days(double hours) => Math.Max(1, (int)Math.Round(hours / 8)).ToString(CultureInfo.CurrentCulture);
    private static string Weeks(double hours) => Math.Max(1, (int)Math.Round(hours / 40)).ToString(CultureInfo.CurrentCulture);

    private static int Round(int n) => n < 10_000 ? (int)Math.Round(n / 100.0) * 100 : (int)Math.Round(n / 1000.0) * 1000;

    /// <summary>How big it is: only rows that say something.</summary>
    public static List<(string Label, string Value)> Size(ScanReport r)
    {
        var m = r.Metrics;
        var rows = new List<(string, string)>
        {
            (Lang.T("Files", "Dateien"), Lang.German ? $"{m.Files:N0} Dateien ({Bytes(m.Bytes)}), davon {m.CsFiles:N0} C#" : $"{m.Files:N0} files ({Bytes(m.Bytes)}), {m.CsFiles:N0} of them C#"),
            (Lang.T("Reading time", "Lesezeit"), char.ToUpperInvariant(Reading(m.ReviewHours.Low, m.ReviewHours.High)[0]) + Reading(m.ReviewHours.Low, m.ReviewHours.High)[1..]
                             + Lang.T(", at 200 to 400 lines an hour", ", bei 200 bis 400 Zeilen pro Stunde"))
        };
        if (m.XamlLines > 0) rows.Add(("XAML", Lang.German ? $"{m.XamlLines:N0} Zeilen Fensterlayout" : $"{m.XamlLines:N0} lines of window layout"));
        if (m.GeneratedFiles > 0) rows.Add((Lang.T("Generated", "Generiert"), Lang.German
            ? $"{m.GeneratedSloc:N0} Zeilen in {m.GeneratedFiles} {(m.GeneratedFiles == 1 ? "Datei" : "Dateien")}, von Werkzeugen erzeugt und nicht mitgezählt"
            : $"{m.GeneratedSloc:N0} lines in {m.GeneratedFiles} file{(m.GeneratedFiles == 1 ? "" : "s")}, made by tools and not counted"));
        if (m.PInvokes > 0 || m.UnsafeBlocks > 0 || m.UnsafeAllowedIn.Count > 0 || m.UncheckedCalls > 0 || m.ComTypes > 0)
        {
            var parts = new List<string>();
            if (Lang.German)
            {
                if (m.PInvokes > 0) parts.Add($"{m.PInvokes} {(m.PInvokes == 1 ? "Aufruf" : "Aufrufe")} in Windows oder anderen Maschinencode (P/Invoke)");
                if (m.UnsafeBlocks > 0) parts.Add($"unsafe-Code an {m.UnsafeBlocks} {(m.UnsafeBlocks == 1 ? "Stelle" : "Stellen")}");
                if (m.UncheckedCalls > 0) parts.Add($"Prüfungen umgangen an {m.UncheckedCalls} {(m.UncheckedCalls == 1 ? "Stelle" : "Stellen")} (Unsafe, MemoryMarshal, Marshal auf einer rohen Adresse)");
                if (m.ComTypes > 0) parts.Add($"{m.ComTypes} {(m.ComTypes == 1 ? "COM-Typ" : "COM-Typen")} deklariert");
                if (m.UnsafeAllowedIn.Count > 0) parts.Add("unsafe-Code erlaubt in " + string.Join(", ", m.UnsafeAllowedIn.Select(System.IO.Path.GetFileName)));
                rows.Add(("Nativer Code", string.Join("; ", parts)));
                return rows;
            }
            if (m.PInvokes > 0) parts.Add($"{m.PInvokes} call{(m.PInvokes == 1 ? "" : "s")} into Windows or other machine code (P/Invoke)");
            if (m.UnsafeBlocks > 0) parts.Add($"unsafe code in {m.UnsafeBlocks} place{(m.UnsafeBlocks == 1 ? "" : "s")}");
            if (m.UncheckedCalls > 0) parts.Add($"checks bypassed in {m.UncheckedCalls} place{(m.UncheckedCalls == 1 ? "" : "s")} (Unsafe, MemoryMarshal, Marshal on a raw address)");
            if (m.ComTypes > 0) parts.Add($"{m.ComTypes} COM type{(m.ComTypes == 1 ? "" : "s")} declared");
            if (m.UnsafeAllowedIn.Count > 0) parts.Add("unsafe code allowed in " + string.Join(", ", m.UnsafeAllowedIn.Select(System.IO.Path.GetFileName)));
            rows.Add(("Native code", string.Join("; ", parts)));
        }
        return rows;
    }

    /// <summary>The C# split three ways: app code, tests, comments. Lines, not files.</summary>
    public static (int App, int Tests, int Comments) Split(ScanReport r) => (r.Metrics.AppSloc, r.Metrics.TestSloc, r.Metrics.CommentLines);

    public static string SplitText(ScanReport r)
    {
        var (app, tests, comments) = Split(r);
        var parts = new List<string> { Lang.German ? $"{app:N0} Zeilen App-Code" : $"{app:N0} lines of app code" };
        if (tests > 0) parts.Add(Lang.German ? $"{tests:N0} Tests" : $"{tests:N0} of tests");
        if (comments > 0) parts.Add(Lang.German ? $"{comments:N0} Kommentare" : $"{comments:N0} of comments");
        return string.Join(", ", parts);
    }

    /// <summary>What a project kind is, in plain words.</summary>
    public static string ProjectKind(string kind) => kind switch
    {
        "Tests" => Lang.T("Code that checks the rest. Not part of the app you run.", "Code, der den Rest prüft. Nicht Teil der App, die Sie starten."),
        "App (exe)" => Lang.T("The program itself: what you start.", "Das Programm selbst: das, was Sie starten."),
        _ => Lang.T("Code the program uses, built into it.", "Code, den das Programm verwendet und der in es eingebaut ist.")
    };

    /// <summary>What the scan covered: findings per 1,000 lines, where there are any.</summary>
    public static List<(string Label, string Value)> Coverage(ScanReport r)
    {
        var m = r.Metrics;
        var rows = new List<(string, string)>
        {
            (Lang.T("Findings in the app", "Befunde in der App"), Lang.German
                ? $"{r.AppDensity.ToString("0.0", CultureInfo.CurrentCulture)} je {1000:N0} Zeilen C# ({r.CodeFindings:N0} in {m.AppSloc:N0} Zeilen)"
                : $"{r.AppDensity.ToString("0.0", CultureInfo.CurrentCulture)} per {1000:N0} lines of C# ({r.CodeFindings:N0} in {m.AppSloc:N0} lines)")
        };
        if (m.TestSloc > 0)
            rows.Add((Lang.T("Findings in tests", "Befunde in Tests"), Lang.German
                ? $"{r.TestDensity.ToString("0.0", CultureInfo.CurrentCulture)} je {1000:N0} Zeilen ({r.TestFindings:N0} in {m.TestSloc:N0} Zeilen)"
                : $"{r.TestDensity.ToString("0.0", CultureInfo.CurrentCulture)} per {1000:N0} lines ({r.TestFindings:N0} in {m.TestSloc:N0} lines)"));
        if (r.OtherFindings > 0)
            rows.Add((Lang.T("Build, CI, config", "Build, CI, Konfiguration"), Lang.German
                ? $"{r.OtherFindings:N0} {(r.OtherFindings == 1 ? "Befund" : "Befunde")}, nicht je Zeile gezählt"
                : $"{r.OtherFindings:N0} finding{(r.OtherFindings == 1 ? "" : "s")}, not counted per line"));
        return rows;
    }
}
