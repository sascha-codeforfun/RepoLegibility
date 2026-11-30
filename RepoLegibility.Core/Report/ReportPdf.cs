using System.Globalization;
using System.IO;
using AccessibleDocWriter.Core.Fonts;
using AccessibleDocWriter.Core.Model;
using AccessibleDocWriter.Core.Pdf;

namespace RepoLegibility.Core.Report;

/// <summary>What a saved report consists of, for the line the app shows after saving.</summary>
/// <param name="Pages">Pages written.</param>
/// <param name="Notes">What isn't exactly as meant: a font that had to stand in, characters no font could draw.</param>
public sealed record ReportSaved(int Pages, IReadOnlyList<string> Notes);

/// <summary>
/// The report as a PDF for paper and for the file: A4, light, text only, written for someone who files
/// it as the record that a repo was looked into before it was used: what was scanned (with the zip's
/// hash), what the code does and how clear that is. It ends with the facts: there is no place to sign, since a
/// report that goes through a digital workflow is signed off there, not on paper.
/// It is written in English or in German (<see cref="ReportLanguage"/>); the findings are the same either way.
/// The file is PDF/UA-1 and PDF/A-2a at once: every piece of text is tagged or marked as decoration,
/// headings, tables, lists and links are what they say they are, the fonts are embedded, and the file
/// names its language and title. So it can be read with a screen reader and kept in an archive.
/// </summary>
public static class ReportPdf
{
    /// <summary>The language the file names as its own, for a screen reader: that of the report's words, whatever the code's comments are written in.</summary>
    public static string LanguageTag(ReportLanguage language) => language == ReportLanguage.German ? "de-DE" : "en-US";

    /// <param name="progress">A line on what is being done, and how far it is where that can be said.</param>
    public static (byte[] Pdf, ReportSaved Report) Build(ScanReport r, FontLibrary fonts, Action<string, int?, int?>? progress = null, CancellationToken cancel = default,
        ReportLanguage language = ReportLanguage.English)
    {
        progress?.Invoke("Putting the report together", null, null);
        List<Part> parts;
        string footer, of;
        Document about;
        // The report's own words are chosen here, on this thread; the lines the app shows while it works stay English.
        using (Lang.Use(language))
        {
            parts = Parts(r);
            footer = Footer(r);
            of = Lang.T(" of ", " von ");
            about = new Document
            {
                Title = Lang.T("RepoLegibility report: ", "RepoLegibility-Bericht: ") + r.RepoName,
                Language = LanguageTag(language),
                Description = Lang.German
                    ? $"Was der C#-Quelltext in {r.ZipName} liest, schreibt und ausführt, und wie klar das zu sehen ist. SHA-256 der Zip-Datei: {r.ZipSha256}."
                    : $"What the C# source in {r.ZipName} reads, writes and runs, and how clearly. Zip SHA-256 {r.ZipSha256}.",
                Keywords = "RepoLegibility, " + r.RepoName,
            };
        }
        cancel.ThrowIfCancellationRequested();
        var flow = Flow.Lay(parts, footer, fonts, (done, total) => progress?.Invoke("Laying out the pages", done, total), cancel, of);
        cancel.ThrowIfCancellationRequested();

        progress?.Invoke($"Writing {flow.Layout.Pages.Count:N0} pages", null, null);
        // The scan's time is the file's: the same scan gives the same bytes.
        var (pdf, written) = TaggedPdfWriter.Write(about, flow.Layout, "RepoLegibility " + r.ToolVersion, new DateTimeOffset(r.ScannedAt));
        var notes = written.Notes.ToList();
        if (flow.Replaced > 0)
            notes.Add($"{flow.Replaced:N0} character{(flow.Replaced == 1 ? "" : "s")} no installed font can draw {(flow.Replaced == 1 ? "is" : "are")} shown as a question mark; the file's text keeps {(flow.Replaced == 1 ? "it" : "them")}.");
        return (pdf, new ReportSaved(written.Pages, notes));
    }

    /// <summary>
    /// Builds the report and writes it to a file. A stopped or failed save leaves no file behind, and an
    /// existing file of that name as it was: the report is written beside it first and moved into place.
    /// </summary>
    public static ReportSaved Save(ScanReport r, string path, FontLibrary fonts, Action<string, int?, int?>? progress = null, CancellationToken cancel = default,
        ReportLanguage language = ReportLanguage.English)
    {
        var (pdf, report) = Build(r, fonts, progress, cancel, language);
        cancel.ThrowIfCancellationRequested();
        string full = Path.GetFullPath(path), temp = full + ".partial";
        try
        {
            File.WriteAllBytes(temp, pdf);
            File.Move(temp, full, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw new ReportException($"Could not write the PDF to {full}: {ex.Message}", ex);
        }
        return report;
    }

    public static string SuggestedName(ScanReport r) =>
        $"{Safe(r.RepoName)}-RepoLegibility-{r.ScannedAt:yyyy-MM-dd}.pdf";

    private static string Safe(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    /// <summary>The line at the foot of every page, before "n of m": app, repo, hash.</summary>
    internal static string Footer(ScanReport r) =>
        $"RepoLegibility {r.ToolVersion} · {r.RepoName} · zip SHA-256 {r.ZipSha256[..Math.Min(16, r.ZipSha256.Length)]}… · {Lang.T("page", "Seite")} ";

    // ---- the report, part by part ----------------------------------------------------------------

    internal static List<Part> Parts(ScanReport r)
    {
        var parts = new List<Part>();
        var counted = r.Counted.ToList();
        var sections = new List<(string Id, string Title)>();
        int n = 0;

        Para Heading(string text, bool newPage = false)
        {
            string id = "s" + (++n).ToString(CultureInfo.InvariantCulture);
            sections.Add((id, text));
            return new Para(new Run(text)) { Tag = "H2", Size = 15, Bold = true, Before = 16, After = 5, KeepWithNext = true, BreakBefore = newPage, Anchor = id, Outline = (text, 1) };
        }
        Para Sub(string text) => new(new Run(text)) { Tag = "H3", Size = 11.5, Bold = true, Before = 10, After = 3, KeepWithNext = true, Outline = (text, 2) };
        Para Minor(string text) => new(new Run(text)) { Tag = "H4", Size = 10, Bold = true, Before = 7, After = 2, KeepWithNext = true };
        Para Note(string text) => new(new Run(text)) { Color = Paper.Muted, After = 5 };
        Para Small(string text) => new(new Run(text)) { Size = 9, After = 4 };

        parts.Add(new Para(new Run(Lang.T("RepoLegibility report", "RepoLegibility-Bericht"))) { Size = 10, Color = Paper.Muted });
        parts.Add(new Para(new Run(r.RepoName)) { Tag = "H1", Size = 22, Bold = true, Before = 2, After = 9 });
        parts.Add(Facts(
            ("Zip", $"{r.ZipName} ({FactsText.Bytes(r.ZipBytes)})"),
            ("SHA-256", r.ZipSha256),
            (Lang.T("Scanned", "Scan"), $"{r.ScannedAt:yyyy-MM-dd HH:mm} {Lang.T("with", "mit")} RepoLegibility {r.ToolVersion}")));

        // The contents are filled in at the end, when every section is known.
        int contentsAt = parts.Count;

        // The first pages in plain words, for someone who doesn't read code; the detail follows.
        if (r.Overview is { } o)
        {
            parts.Add(Heading(Lang.T("In plain words", "In einfachen Worten"), newPage: true));
            parts.Add(new Para(new Run(Lang.German ? German.Headline(o.Headline, r.Combinations) : o.Headline)) { Size = 12, Bold = true, After = 7 });
            var answers = new Grid { Columns = [150, 0], LabelColumn = true, Rules = true, After = 6 };
            foreach (var a in o.Answers)
            {
                // The word in the field says what the colour says: a plain no, worth knowing, or read first.
                var (back, ink, word) = a.Serious ? (Paper.ObscuredBack, Paper.ObscuredInk, "Read first")
                    : a.Notable ? (Paper.PartlyBack, Paper.PartlyInk, "Worth knowing") : (Paper.ClearBack, Paper.ClearInk, "Nothing found");
                answers.Rows.Add([new Para(new Run(Lang.German ? German.Question(a.Question) : a.Question)) { Bold = true },
                    new Para(new Run(Lang.German ? German.Standing(word) : word) { Back = back, Color = ink, Bold = true, Size = 8.5 },
                        new Run("  " + (Lang.German ? German.Answer(a.Answer, r.Combinations) : a.Answer)))]);
            }
            parts.Add(answers);

            if (o.Lines.Count > 0)
            {
                parts.Add(Sub(Lang.T("What it reads and changes", "Was es liest und ändert")));
                parts.Add(Facts(o.Lines.Select(l => Lang.German
                    ? (German.Area(l.Area) + (l.Reach.Length > 0 ? ", " + German.Reach(l.Reach) : "") + (l.Tech.Length > 0 ? $" ({German.Tech(l.Tech)})" : ""),
                        string.Join("\n", new[] { l.Changes, l.Reads }.Where(x => x is not null).Select(x => German.Line(x!))))
                    : (l.Area + (l.Reach.Length > 0 ? ", " + l.Reach : "") + (l.Tech.Length > 0 ? $" ({l.Tech})" : ""),
                        string.Join("\n", new[] { l.Changes?.Line, l.Reads?.Line }.Where(x => x is not null)))).ToArray()));
            }

            if (r.Combinations.Count > 0)
            {
                parts.Add(Sub(Lang.T("Findings in combination", "Befunde in Kombination")));
                parts.Add(Note(Lang.T(Combined.DeclaredIsNotSafe, German.DeclaredIsNotSafe)));
                foreach (var c in r.Combinations)
                {
                    // Declared or mentioned: neutral, never the "clear" green; a README doesn't make anything safe.
                    var (back, ink) = c.Declaration.Kind switch
                    {
                        DeclarationKind.Declared when c.Expected => (Paper.UntracedBack, Paper.UntracedInk),
                        DeclarationKind.Mentioned => (Paper.UntracedBack, Paper.UntracedInk),
                        _ => (Paper.PartlyBack, Paper.PartlyInk)
                    };
                    var box = new Box { Pad = 0, After = 6, KeepStart = 40 };
                    // Each line in one language: the sentence is German where every part of it has a German form.
                    bool de = Lang.German;
                    box.Parts.Add(new Para(new Run(de ? German.Standing(c.Standing) : c.Standing) { Back = back, Color = ink, Bold = true, Size = 8.5 },
                        new Run("  " + (de ? c.SentenceDe ?? c.Sentence : c.Sentence)) { Bold = true }) { After = 1 });
                    box.Parts.Add(new Para(new Run(de ? German.Declared(c.Declaration) : c.Declaration.Text)) { Size = 9, Color = Paper.Muted });
                    box.Parts.Add(new Para(new Run(de && c.CheckDe is { } check ? (check.StartsWith("Zu lesen: ", StringComparison.Ordinal) ? "Vor dem Bauen zu lesen: " + check["Zu lesen: ".Length..] : "Vor dem Bauen: " + check) : "Before building: " + c.Check)) { Size = 9, Color = Paper.Muted });
                    if (c.Members.Count > 0)
                    {
                        var members = new Para(new Run(Lang.T("The findings: ", "Die Befunde: "))) { Size = 9, Color = Paper.Muted };
                        for (int i = 0; i < c.Members.Count; i++)
                        {
                            if (i > 0) members.Runs.Add(new Run(", "));
                            members.Runs.Add(KeyLink(c.Members[i]));
                        }
                        box.Parts.Add(members);
                    }
                    parts.Add(box);
                }
            }

            // What to read before building, by when it runs.
            var checklist = Combined.Checklist(r, Lang.German);
            if (checklist.Count > 0)
            {
                parts.Add(Sub(Lang.T("Before building", "Vor dem Bauen")));
                foreach (var g in checklist)
                {
                    parts.Add(Minor(g.Heading));
                    var list = new Bullets { After = 3 };
                    foreach (var item in g.Items) list.Items.Add(new Para(new Run(item)) { Size = 9.5, After = 1.5 });
                    parts.Add(list);
                }
            }

            // The kinds that occur, in plain words: the glossary for the first pages.
            var kinds = counted.Select(f => f.Kind).Distinct().OrderBy(k => Names.Of(k), StringComparer.Ordinal).ToList();
            if (kinds.Count > 0)
            {
                parts.Add(Sub(Lang.T("What the words mean", "Was die Wörter bedeuten")));
                var words = kinds.Select(k => (Names.Of(k), Names.Explain(k)))
                    // A German report gives the grade's English name beside it, as the window and the AI report say it.
                    .Concat(Enumerable.Reverse(Enum.GetValues<Legibility>()).Select(l => (Names.Of(l) + (Lang.German ? $" ({English(l)})" : ""), Names.Explain(l)))).ToList();
                // The mark some findings carry, explained once where any has it.
                if (counted.Any(f => f.OutsideChecks)) words.Add((OutsideChecksName, Lang.T(Names.OutsideChecksExplain, German.OutsideChecksExplain)));
                parts.Add(Facts(words.ToArray()));
            }
        }

        parts.Add(Heading(Lang.T("About this report", "Über diesen Bericht"), newPage: true));
        parts.Add(Small(Lang.German
            ? $"Dieser Bericht führt auf, was der C#-Quelltext in {r.ZipName} (SHA-256 oben) berührt: Dateien, die Registry, das Netzwerk, " +
              "Programme und Anmeldedaten, und ob er Administratorrechte verlangt. Jeder Befund hat einen Bereich und eine Lesbarkeit: " +
              "Klar, Laufzeit, Nicht verfolgt, Undurchsichtig oder Verschleiert. Verschleiert und Undurchsichtig kennzeichnen Code, den ein Mensch lesen muss; keines von beiden ist ein Urteil. " +
              "Der Scan liest den Quelltext, ohne ihn zu kompilieren oder auszuführen. Er liest keine NuGet-Pakete, keine Binärdateien im Repo und keinen Code, der erst zur Laufzeit von außen " +
              "nachgeladen wird (aus dem Netz oder aus einer Datei, die nicht zum Repo gehört) oder den die App selbst erzeugt, und manche Spuren enden, bevor der Quelltext zeigt, woher ein Wert kommt; jede sagt, wo. " +
              "Befunde mit dem Vermerk „von der App nicht aufgerufen“ liegen in Code, den nur die Tests des Repos aufrufen. " +
              "Dies ist eine Karte dessen, was der Code berührt, kein Urteil darüber, ob er sicher ist."
            : $"This report lists what the C# source in {r.ZipName} (SHA-256 above) touches: files, the registry, the network, " +
            "programs and credentials, and whether it asks for administrator rights. Each finding has a scope and a legibility: " +
            "Clear, Run time, Untraced, Opaque or Obscured. Obscured and Opaque mark code a person has to read; neither is a verdict. The scan reads the " +
            "source without compiling or running it. It doesn't read NuGet packages, binaries in the repo, or code that is only brought in at run time " +
            "(downloaded, or loaded from a file outside the repo) or that the app generates itself, and some traces stop before the source shows where a value comes from; each says where. " +
            "Findings marked \"not called by the app\" sit in code only the repo's tests call. " +
            "This is a map of what the code involves, not a verdict on whether it is safe."));

        parts.Add(Heading(Lang.T("Summary", "Zusammenfassung")));
        int native = counted.Count(f => f.Kind == FindingKind.NativeCode), com = counted.Count(f => f.Kind == FindingKind.Com), memory = counted.Count(f => f.Kind == FindingKind.UncheckedMemory);
        int shipped = r.Packages.Count(p => !p.TestOnly), testOnly = r.Packages.Count(p => p.TestOnly);
        string density = r.AppDensity.ToString("0.0", CultureInfo.CurrentCulture), testDensity = r.TestDensity.ToString("0.0", CultureInfo.CurrentCulture);
        parts.Add(Lang.German
            ? Facts(
                ("Befunde", $"{counted.Count} außerhalb der Tests: {r.Obscured} verschleiert, {r.Opaque} undurchsichtig, {r.Untraced} nicht verfolgt, {r.PartlyClear} Laufzeit, {r.Clear} klar" +
                            (r.Findings.Count > counted.Count ? $"; {r.Findings.Count - counted.Count} in Tests" : "")),
                ("Nach Bereich", string.Join(" · ", Enum.GetValues<Scope>().Select(s => $"{Names.Of(s)} {counted.Count(f => f.Scope == s)}"))),
                ("Administrator", r.Admin ? "Ja: Die App läuft mit erhöhten Rechten oder fordert sie an." : "Keine Rechteerhöhung gefunden."),
                (OutsideChecksName, r.OutsideChecks == 0 ? "Keine: kein nativer Code, kein COM und kein ungeprüfter Speicher."
                    : $"{r.OutsideChecks}: nativer Code {native}, COM {com}, ungeprüfter Speicher {memory}"),
                ("Schreibzugriffe", $"{r.Writes} {(r.Writes == 1 ? "Codestelle schreibt oder löscht" : "Codestellen schreiben oder löschen")}, an {r.Paths} {(r.Paths == 1 ? "Ort" : "verschiedenen Orten")}"),
                ("Befunde (App)", $"{density} je {1000:N0} Zeilen C# ({r.CodeFindings:N0} in {r.Metrics.AppSloc:N0} Zeilen)"),
                ("Befunde (Build, CI, Konfiguration)", $"{r.OtherFindings:N0}, in der Dichte nicht mitgezählt"),
                ("Befunde (Tests)", r.Metrics.TestSloc == 0 ? "Kein Testcode" : $"{testDensity} je {1000:N0} Zeilen ({r.TestFindings:N0} in {r.Metrics.TestSloc:N0} Zeilen)"),
                ("Code", $"{r.Metrics.Sloc:N0} Zeilen C#, {r.Metrics.CommentLines:N0} Kommentarzeilen, {r.Metrics.XamlLines:N0} Zeilen XAML"),
                ("Lesezeit", $"{AiExport.Hours(r.Metrics.ReviewHours.Low).Replace('.', ',')} bis {AiExport.Hours(r.Metrics.ReviewHours.High).Replace('.', ',')} für eine sorgfältige Durchsicht (200–400 Zeilen pro Stunde)"),
                ("Black Boxes", r.BlackBoxes.Count == 0 ? "Keine." : $"{r.BlackBoxes.Count} kompilierte Datei(en) oder Archiv(e); siehe Fakten."),
                ("Abhängigkeiten", $"{shipped} NuGet-Paket(e) im ausgelieferten Code, {testOnly} in Tests"))
            : Facts(
                ("Findings", $"{counted.Count} outside tests: {r.Obscured} obscured, {r.Opaque} opaque, {r.Untraced} untraced, {r.PartlyClear} run time, {r.Clear} clear" +
                             (r.Findings.Count > counted.Count ? $"; {r.Findings.Count - counted.Count} in tests" : "")),
                ("By scope", string.Join(" · ", Enum.GetValues<Scope>().Select(s => $"{Names.Of(s)} {counted.Count(f => f.Scope == s)}"))),
                ("Administrator", r.Admin ? "Yes: the app runs elevated or asks for elevation." : "No elevation found."),
                (Names.OutsideChecks, r.OutsideChecks == 0 ? "None: no native code, no COM and no unchecked memory."
                    : $"{r.OutsideChecks}: native code {native}, COM {com}, unchecked memory {memory}"),
                ("Writes", $"{r.Writes} code passage{(r.Writes == 1 ? " writes or deletes" : "s write or delete")}, to {r.Paths} distinct place{(r.Paths == 1 ? "" : "s")}"),
                ("Findings (app)", $"{density} per {1000:N0} lines of C# ({r.CodeFindings:N0} in {r.Metrics.AppSloc:N0} lines)"),
                ("Findings (build, CI, config)", $"{r.OtherFindings:N0}, not counted in the density"),
                ("Findings (tests)", r.Metrics.TestSloc == 0 ? "No test code" : $"{testDensity} per {1000:N0} lines ({r.TestFindings:N0} in {r.Metrics.TestSloc:N0} lines)"),
                ("Code", $"{r.Metrics.Sloc:N0} lines of C#, {r.Metrics.CommentLines:N0} comment lines, {r.Metrics.XamlLines:N0} lines of XAML"),
                ("Reading time", $"{AiExport.Hours(r.Metrics.ReviewHours.Low)} to {AiExport.Hours(r.Metrics.ReviewHours.High)} for a careful review (200–400 lines an hour)"),
                ("Black boxes", r.BlackBoxes.Count == 0 ? "None." : $"{r.BlackBoxes.Count} compiled file(s) or archive(s); see Facts."),
                ("Dependencies", $"{shipped} NuGet package(s) in shipped code, {testOnly} in tests")));

        parts.Add(new Para(new Run(Lang.German
            ? "Der Bereich sagt, wie weit ein Befund reicht: App (der eigene Ordner), Benutzer (das Benutzerprofil, HKCU, die Anmeldedaten des Benutzers), " +
              "Admin (braucht Administratorrechte: Änderungen für den ganzen Computer, Dienste, die Firewall, Starts mit erhöhten Rechten; was jeder Benutzer lesen darf, zählt als Benutzer), Webdienst (entfernte Endpunkte). " +
              "Die Lesbarkeit sagt, wie gut der Quelltext es zeigt: Klar (was und wo stehen im Quelltext), Laufzeit (die Art der Handlung ist bekannt; das Ziel entscheidet sich, während die App " +
              "läuft, durch Einstellungen, Eingaben oder die Kommandozeile), Nicht verfolgt (der Scan hat aufgehört, bevor er fand, woher ein Wert kommt; die Gründe sagen, " +
              "wo), Undurchsichtig (der Quelltext kann von Natur aus nicht zeigen, was geschieht: ein berechneter Name, geladener Code), Verschleiert (der Quelltext enthält es, " +
              "aber so geschrieben, dass es sich nicht lesen lässt: kodiert, aus Zeichencodes oder Bruchstücken zusammengesetzt). Der Scan liest den Quelltext und führt nichts aus. " +
              "In der App und im KI-Bericht heißen die Stufen Clear, Run time, Untraced, Opaque und Obscured, die Bereiche App, User, Admin und Web service. " +
              German.TargetNotation + " " + German.LocalNetworkNote + (native > 0 ? " " + German.LibrarySearchNote : "")
            :
            "Scope is how far a finding reaches: App (its own folder), User (the user's profile, HKCU, the user's credentials), " +
            "Admin (needs administrator rights: machine-wide changes, services, the firewall, elevated starts; a read any user can do is User), Web service (remote endpoints). Legibility is how well the source shows it: " +
            "Clear (what and where are in the source), Run time (the kind of action is known; the target is decided when the " +
            "app runs, by settings, input or the command line), Untraced (the scan stopped before it found where a value comes from; the reasons say " +
            "where), Opaque (the source can't show what happens, by nature: a computed name, loaded code), Obscured (the source holds it, " +
            "but written so it can't be read: encoded, built from character codes or fragments). The scan reads the source and runs nothing. " +
            Names.TargetNotation + " " + Names.LocalNetworkNote + (native > 0 ? " " + Names.LibrarySearchNote : "")))
        { Size = 9, Color = Paper.Muted, Before = 5, After = 4 });

        var obscured = counted.Where(f => f.Legibility == Legibility.Obscured).ToList();
        var opaque = counted.Where(f => f.Legibility == Legibility.Opaque).ToList();
        var untraced = counted.Where(f => f.Legibility == Legibility.Untraced).ToList();
        var partly = counted.Where(f => f.Legibility == Legibility.PartlyClear).ToList();
        var clear = counted.Where(f => f.Legibility == Legibility.Clear).ToList();
        var tests = r.Findings.Where(f => f.Origin == Origin.Tests).ToList();

        if (obscured.Count > 0)
        {
            parts.Add(Heading(Lang.T("Obscured findings", "Verschleierte Befunde") + $" ({obscured.Count})"));
            parts.Add(Note(Lang.T("Written so the source doesn't show them plainly. Read these first; where the scan worked out the value, it's shown.",
                "So geschrieben, dass der Quelltext sie nicht offen zeigt. Diese zuerst lesen; wo der Scan den Wert ermitteln konnte, ist er angegeben.")));
            foreach (var f in obscured) parts.Add(Card(f, withCode: true));
        }

        string none = Lang.T("None.", "Keine.");
        parts.Add(Heading(Lang.T("Opaque findings", "Undurchsichtige Befunde") + $" ({opaque.Count})"));
        if (opaque.Count == 0) parts.Add(Note(none));
        foreach (var f in opaque) parts.Add(Card(f, withCode: true));

        parts.Add(Heading(Lang.T("Untraced findings", "Nicht verfolgte Befunde") + $" ({untraced.Count})"));
        parts.Add(Note(untraced.Count == 0 ? none
            : Lang.T("The scan didn't reach where a value comes from. Each says where it stopped; the code is shown so a reader can take it from there.",
                "Der Scan ist nicht bis dorthin gekommen, woher ein Wert stammt. Jeder Befund sagt, wo er aufgehört hat; der Code ist abgedruckt, damit ein Leser von dort weitermachen kann.")));
        foreach (var f in untraced) parts.Add(Card(f, withCode: true));

        parts.Add(Heading(Lang.T("Run-time findings", "Laufzeit-Befunde") + $" ({partly.Count})"));
        if (partly.Count == 0) parts.Add(Note(none));
        foreach (var f in partly) parts.Add(Card(f, withCode: false));

        parts.Add(Heading(Lang.T("Clear findings", "Klare Befunde") + $" ({clear.Count})"));
        parts.Add(clear.Count == 0 ? Note(none) : Compact(clear));

        if (tests.Count > 0)
        {
            parts.Add(Heading(Lang.T("In tests", "In Tests") + $" ({tests.Count})"));
            parts.Add(Note(Lang.T("Test code doesn't ship, but it runs on every machine that runs the tests.",
                "Testcode wird nicht ausgeliefert, läuft aber auf jedem Computer, der die Tests ausführt.")));
            parts.Add(Compact(tests));
        }

        // The facts in the same four groups as the window, after the same sentence.
        parts.Add(Heading(Lang.T("Facts", "Fakten")));
        parts.Add(new Para(new Run(FactsText.Headline(r))) { Size = 11, Bold = true, After = 5 });

        string lineWord = Lang.T("lines", "Zeilen");
        parts.Add(Sub(Lang.T("How big is it", "Wie groß ist es")));
        var size = FactsText.Size(r);
        if (r.Metrics.Sloc > 0) size.Insert(1, (Lang.T("Lines of C#", "Zeilen C#"), FactsText.SplitText(r)));
        parts.Add(Facts(size.ToArray()));
        if (r.Metrics.Largest.Count > 0)
            parts.Add(Facts(250, r.Metrics.Largest.Select(l => (l.Path, $"{l.Sloc:N0} {lineWord}")).ToArray()));

        parts.Add(Sub(Lang.T("How it's built", "Wie es aufgebaut ist")));
        var projects = r.Projects.Select(p => (p.Path, $"{ProjectKindName(p.Kind)}: {FactsText.ProjectKind(p.Kind)} {string.Join(", ", p.Frameworks)}{(p.Ui.Length > 0 ? ", " + p.Ui : "")}, {p.Sloc:N0} {lineWord}")).ToArray();
        parts.Add(projects.Length == 0 ? Note(Lang.T("No project files found.", "Keine Projektdateien gefunden.")) : Facts(210, projects));
        if (r.Metrics.ByExtension.Count > 0)
            parts.Add(Facts((Lang.T("File types", "Dateitypen"), string.Join(", ", r.Metrics.ByExtension.Take(12).Select(e => $"{e.Extension} {e.Count:N0}")))));

        parts.Add(Sub(Lang.T("What comes from outside", "Was von außen kommt")));
        parts.Add(Note(Lang.T("Code and addresses this repo depends on but doesn't contain. Each is a link you take on with the repo.",
            "Code und Adressen, von denen dieses Repo abhängt, die es aber nicht enthält. Jede ist eine Verbindung, die Sie mit dem Repo übernehmen.")));

        parts.Add(Minor(Lang.T("Dependencies", "Abhängigkeiten")));
        var deps = r.Packages.Select(p => ($"NuGet {p.Name}", $"{p.Version} in {p.Project}{(p.TestOnly ? Lang.T(" (tests only)", " (nur Tests)") : "")}"))
            .Concat(r.References.Where(x => x.Kind != "Project").Select(x => (x.Kind + " " + x.Name, "in " + x.From)))
            .Concat(r.CiActions.Select(a => ("CI " + a.Uses, a.Pinned ? Lang.T("pinned to a commit", "auf einen Commit festgelegt") : Lang.T("not pinned to a commit", "nicht auf einen Commit festgelegt"))))
            .ToArray();
        parts.Add(deps.Length == 0 ? Note(none) : Facts(250, deps));

        parts.Add(Minor(Lang.T("Black boxes", "Black Boxes")));
        parts.Add(r.BlackBoxes.Count == 0 ? Note(Lang.T("None: no compiled code or archives in the zip.", "Keine: kein kompilierter Code und keine Archive in der Zip-Datei."))
            : Facts(210, r.BlackBoxes.Select(b => (b.Path, $"{(Lang.German ? German.BoxKind(b.Kind) ?? b.Kind : b.Kind)}, {FactsText.Bytes(b.Bytes)}, SHA-256 {b.Sha256}")).ToArray()));

        parts.Add(Minor(Lang.T("Web addresses named in the code and its configuration", "Webadressen, die im Code und in seiner Konfiguration stehen")));
        parts.Add(r.Endpoints.Count == 0 ? Note(none)
            : Facts(270, r.Endpoints.Take(150).Select(e => (Lang.German ? German.EndpointMark(e.Display) : e.Display, string.Join(", ", e.Where.Take(2)))).ToArray()));
        if (r.Endpoints.Count > 150) parts.Add(Note(Lang.German ? $"… und {r.Endpoints.Count - 150} weitere." : $"… and {r.Endpoints.Count - 150} more."));

        parts.Add(Sub(Lang.T("What the scan covered", "Was der Scan erfasst hat")));
        parts.Add(Facts(FactsText.Coverage(r).ToArray()));
        parts.Add(Minor(Lang.T("Not covered by the scan", "Vom Scan nicht erfasst")));
        if (r.NotCovered.Count == 0) parts.Add(Note(Lang.T("Nothing reported.", "Nichts gemeldet.")));
        else
        {
            var list = new Bullets { Before = 2, After = 5 };
            foreach (var item in r.NotCovered) list.Items.Add(new Para(new Run(Lang.German ? German.NotCovered(item) ?? item : item)) { After = 1.5 });
            parts.Add(list);
        }

        // The contents, now that every section has its name: each line jumps to its section.
        string contentsWord = Lang.T("Contents", "Inhalt");
        var contents = new List<Part> { new Para(new Run(contentsWord)) { Tag = "H2", Size = 15, Bold = true, Before = 16, After = 5, KeepWithNext = true, Outline = (contentsWord, 1) } };
        var lines = new Bullets();
        foreach (var (id, title) in sections) lines.Items.Add(new Para(new Run(title) { Jump = id, JumpWords = Lang.T("Section: ", "Abschnitt: ") + title }) { After = 1 });
        contents.Add(lines);
        contents.Add(new Para(new Run(Lang.T(
            "In the PDF each line jumps to its section, a finding's key jumps to the finding, and the bookmarks list every section and finding.",
            "Im PDF führt jede Zeile zu ihrem Abschnitt, der Schlüssel eines Befunds zum Befund, und die Lesezeichen führen jeden Abschnitt und jeden Befund auf.")))
        { Size = 9, Color = Paper.Muted, Before = 7 });
        parts.InsertRange(contentsAt, contents);
        return parts;
    }

    /// <summary>A finding's number and key, leading to its card or its row.</summary>
    private static Run KeyLink(Finding f) => new($"#{f.Id} {f.Key}") { Jump = f.Key, JumpWords = $"{Lang.T("Finding", "Befund")} #{f.Id}, {f.Key}" };

    private static string OutsideChecksName => Lang.T(Names.OutsideChecks, German.OutsideChecks);

    /// <summary>A grade's English name, whatever language the report is in: what the window and the AI report call it.</summary>
    private static string English(Legibility legibility)
    {
        using (Lang.Use(ReportLanguage.English)) return Names.Of(legibility);
    }

    private static string ProjectKindName(string kind) => !Lang.German ? kind : kind switch
    {
        "Tests" => "Tests",
        "App (exe)" => "App (exe)",
        "Library" => "Bibliothek",
        _ => kind
    };

    private static string Short(string s) => s.Length > 90 ? s[..87] + "…" : s;

    /// <summary>Label and value rows: the label names its row.</summary>
    private static Grid Facts(params (string Label, string Value)[] rows) => Facts(150, rows);

    /// <param name="labelWidth">The label column's width: wider where the labels are paths or addresses.</param>
    private static Grid Facts(double labelWidth, (string Label, string Value)[] rows)
    {
        var grid = new Grid { Columns = [labelWidth, 0], LabelColumn = true, After = 5 };
        foreach (var (label, value) in rows)
            grid.Rows.Add([new Para(new Run(label)) { Color = Paper.Muted }, new Para(new Run(value))]);
        return grid;
    }

    private static Run Badge(string text, (Rgb Back, Rgb Ink) colours) => new(text) { Back = colours.Back, Color = colours.Ink, Bold = true, Size = 8.5 };

    /// <summary>One call of a helper: where it points and why, in German only where both have a German form.</summary>
    private static string CallLine(CallSite c, bool german)
    {
        string english = c.Target + (c.Reason is { Length: > 0 } why ? " · " + why : "");
        if (!german || German.Target(c.Target) is not { } place) return english;
        if (c.Reason is not { Length: > 0 } reason) return place;
        return German.Reason(reason) is { } said ? place + " · " + said : english;
    }

    /// <summary>One finding in full: what, where, where it's decided, notes, the trace and (for opaque ones) the code.</summary>
    private static Box Card(Finding f, bool withCode)
    {
        var colours = Paper.Of(f.Legibility);
        // A stripe in the legibility's colour on the left: readable in greyscale too, and the tag says the word.
        var card = new Box { Back = Paper.CardBack, Stripe = colours.Ink, Pad = 9, After = 8, KeepStart = 76 };

        // The summary heads the card, so the bookmarks and a screen reader's list of headings name the findings.
        // In a German report each line of the card is said in German where it has a German form, and stays as the
        // scan wrote it where it has none: a line is in one language, never half.
        bool german = Lang.German;
        var summary = german ? German.Summary(f.Summary) ?? f.Summary : f.Summary;
        card.Parts.Add(new Para(new Run($"#{f.Id}  ") { Color = Paper.Muted }, new Run(summary))
        { Tag = "H3", Size = 10.5, Bold = true, After = 2, KeepWithNext = true, Anchor = f.Key, Outline = (Short($"#{f.Id} {summary}"), 2) });

        var head = new Para(new Run(f.Key + "  ") { Mono = true, Color = Paper.Muted }, Badge(Names.Of(f.Legibility), colours), new Run("  "),
            new Run(Names.Of(f.Scope)) { Bold = true, Color = f.Scope == Scope.Admin ? Paper.AdminInk : Paper.Ink },
            new Run("  ·  " + Names.Of(f.Kind) + (f.Origin != Origin.App ? "  ·  " + Names.Of(f.Origin) : "") + string.Concat(f.Marks().Select(m => "  ·  " + (Lang.German ? German.Mark(m) : m)))) { Color = Paper.Muted })
        { Size = 9, After = 3 };
        card.Parts.Add(head);

        if (f.LooksInside is { } inside)
            card.Parts.Add(new Para(new Run(german && German.LooksInside(inside) is { } reach ? "Greift zu auf: " + reach : "Looks inside: " + inside)) { Size = 9.5, After = 1 });
        if (f.WhoDecides is { } who)
            card.Parts.Add(new Para(new Run(german && German.Who(who) is { } decides ? "Wer entscheidet: " + decides : "Who decides: " + who)) { Size = 9.5, After = 2 });

        var where = new Para(new Run($"{f.File}:{f.Line}") { Mono = true }) { Size = 9.5, After = 2 };
        if (f.Excerpt?.Member is { } member) where.Runs.Add(new Run("  in " + member) { Color = Paper.Muted });
        where.Runs.Add(new Run("   " + f.Call) { Mono = true, Color = Paper.Muted });
        card.Parts.Add(where);

        // The target where the summary doesn't already say it: a COM interface's GUID, a library's functions.
        if (!f.Summary.Contains(f.Target, StringComparison.Ordinal))
            card.Parts.Add(german && German.Target(f.Target) is { } place
                ? new Para(new Run("Ziel: ") { Color = Paper.Muted }, new Run(place)) { Size = 9.5, After = 2 }
                : new Para(new Run("Target: ") { Color = Paper.Muted }, new Run(f.Target)) { Size = 9.5, After = 2 });
        // A German reason says what it is itself ("Quelle: …", "Abhängig von: …"), so it stands without a label.
        foreach (var reason in f.Reasons)
            card.Parts.Add(new Para(new Run(german && German.Reason(reason) is { } why ? why : "Decided: " + reason)) { Size = 9.5, After = 1 });
        foreach (var note in f.Notes)
            card.Parts.Add(new Para(new Run(german && German.CardNote(note) is { } said ? "Hinweis: " + said : "Note: " + note)) { Size = 9.5, Color = Paper.Muted, After = 1 });

        if (f.Calls.Count > 0)
        {
            int shown = Math.Min(f.Calls.Count, withCode ? 12 : 6);
            card.Parts.Add(new Para(new Run(Lang.T("Calls that decide it", "Aufrufe, die es bestimmen") + $" ({f.Calls.Count + f.CallsNotFollowed})")) { Size = 8.5, Color = Paper.Muted, Before = 4, KeepWithNext = true });
            var calls = new Bullets();
            foreach (var c in f.Calls.Take(shown))
                calls.Items.Add(new Para(new Run($"{c.File}:{c.Line}  ") { Mono = true, Color = Paper.Muted }, Badge(Names.Of(c.Legibility), Paper.Of(c.Legibility)) with { Size = 7.5 },
                    new Run("  " + CallLine(c, german))) { Size = 8.5 });
            int left = f.Calls.Count - shown + f.CallsNotFollowed;
            if (left > 0) calls.Items.Add(new Para(new Run($"… {left} " + Lang.T("more", "weitere"))) { Size = 8.5, Color = Paper.Muted });
            card.Parts.Add(calls);
        }

        if (f.Trace.Count > 0)
        {
            int shown = withCode ? 8 : 4;
            card.Parts.Add(new Para(new Run(Lang.T("Trace, nearest first", "Spur, nächste Stelle zuerst"))) { Size = 8.5, Color = Paper.Muted, Before = 4, KeepWithNext = true });
            var trace = new Bullets();
            foreach (var step in f.Trace.Take(shown))
                trace.Items.Add(new Para(new Run($"{step.File}:{step.Line}  ") { Mono = true, Color = Paper.Muted }, new Run(step.Code) { Mono = true }) { Size = 8 });
            if (f.Trace.Count > shown) trace.Items.Add(new Para(new Run($"… {f.Trace.Count - shown} " + Lang.T("more steps", "weitere Schritte"))) { Size = 8.5, Color = Paper.Muted });
            card.Parts.Add(trace);
        }

        if (withCode && f.Excerpt is { } x) card.Parts.Add(Code(x, f.File));
        return card;
    }

    /// <summary>The code around a finding. C# and XML are marked for print without colour: keywords and tag names bold, comments grey italic.</summary>
    private static CodeBlock Code(Excerpt x, string file)
    {
        var spans = file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? Highlight.Lines(x.Lines)
            : Highlight.IsXml(file) ? Highlight.Xml(x.Lines) : null;
        var code = new CodeBlock { Before = 5 };
        int width = (x.FirstLine + x.Lines.Count).ToString(CultureInfo.InvariantCulture).Length;
        for (int i = 0; i < x.Lines.Count; i++)
        {
            int line = x.FirstLine + i;
            var runs = spans is null
                ? [new Run(x.Lines[i])]
                : spans[i].Select(span => span.Kind switch
                {
                    SpanKind.Keyword => new Run(span.Text) { Bold = true },
                    SpanKind.Comment => new Run(span.Text) { Color = Paper.Muted, Italic = true },
                    _ => new Run(span.Text)
                }).ToList();
            // The number is padded with spaces that don't collapse, so the code's first column stays one column.
            code.Lines.Add((line.ToString(CultureInfo.InvariantCulture).PadLeft(width, ' '), runs, line == x.Focus));
        }
        return code;
    }

    /// <summary>Many findings in one table: key, scope, kind, where and target. Each row is a place its key leads to.</summary>
    private static Grid Compact(IEnumerable<Finding> findings)
    {
        var grid = new Grid { Columns = [78, 44, 86, 0], HeaderRow = true, Rules = true, After = 6 };
        string[] heads = Lang.German ? ["Befund", "Bereich", "Art", "Wo und Ziel"] : ["Finding", "Scope", "Kind", "Where and target"];
        grid.Rows.Add([.. heads.Select(h => new Para(new Run(h)) { Size = 8.5, Bold = true })]);
        grid.Anchors.Add(null);
        foreach (var f in findings)
        {
            grid.Rows.Add([
                new Para(new Run($"#{f.Id} {f.Key}")) { Size = 8.5, Color = Paper.Muted },
                new Para(new Run(Names.Short(f.Scope))) { Size = 8.5, Color = f.Scope == Scope.Admin ? Paper.AdminInk : Paper.Ink },
                new Para(new Run(Names.Of(f.Kind))) { Size = 8.5 },
                new Para(new Run($"{f.File}:{f.Line}\n") { Mono = true }, new Run(Lang.German ? German.Place(f.Target) : f.Target) { Color = Paper.Muted }) { Size = 8.5 }]);
            grid.Anchors.Add(f.Key);
        }
        return grid;
    }
}
