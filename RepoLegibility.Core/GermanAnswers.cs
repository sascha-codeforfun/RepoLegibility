using System.Text.RegularExpressions;

namespace RepoLegibility.Core;

/// <summary>
/// The answers of the first page that are made from findings and their combinations, in German: what starts on
/// its own, what changes for all users, where it goes on the network, what is hidden, what the README says.
/// Each is taken apart where the scan joined it, each part is said in German, and an answer with a part that has
/// no German form stays English as a whole.
/// </summary>
public static partial class German
{
    private static string? MoreAnswers(string answer, IReadOnlyList<Combination> combinations) =>
        StartsOnItsOwn(answer, combinations) ?? ForAllUsers(answer) ?? Network(answer) ?? HiddenAnswer(answer) ?? ChecksAnswer(answer) ?? Readme(answer, combinations);

    private static string Stellen(string n) => n == "1" ? "1 Stelle" : n + " Stellen";

    // ---- does it start on its own -------------------------------------------------------------------------

    private static string? StartsOnItsOwn(string answer, IReadOnlyList<Combination> combinations)
    {
        if (combinations.FirstOrDefault(c => c.Rule == "stays") is not { SentenceDe: { } sentence } stays) return null;
        string after = stays.Sentence[(stays.Sentence.IndexOf(':') + 1)..].Trim();
        string german = sentence[(sentence.IndexOf(':') + 1)..].Trim();
        return answer == "Yes: " + after ? "Ja: " + german : answer == "Possibly: it " + after ? "Möglicherweise: es " + german : null;
    }

    // ---- does it change things for all users --------------------------------------------------------------

    private static readonly (string English, string German)[] ChangeVerbs =
    [
        ("writes and deletes in a folder you choose", "schreibt und löscht in einem gewählten Ordner"),
        ("writes in a folder you choose", "schreibt in einem gewählten Ordner"),
        ("deletes in a folder you choose", "löscht in einem gewählten Ordner"),
        ("mounts a registry hive file under HKLM or HKU while it reads it (RegLoadKey)", "bindet eine Registry-Strukturdatei unter HKLM oder HKU ein, während es sie liest (RegLoadKey)"),
        ("deletes files the scan couldn't trace", "löscht Dateien, die der Scan nicht verfolgen konnte"),
        ("writes registry keys the scan couldn't trace", "schreibt Registry-Schlüssel, die der Scan nicht verfolgen konnte"),
        ("writes files the scan couldn't trace", "schreibt Dateien, die der Scan nicht verfolgen konnte"),
        ("deletes in ", "löscht in: "),
        ("deletes ", "löscht "),
        ("writes ", "schreibt "),
    ];

    /// <summary>"writes HKLM › SOFTWARE\X; turns off Windows Firewall for all profiles; …": each change said in German.</summary>
    private static string? Changes(string list)
    {
        // A change is told from the next by the verb it starts with: a place can hold "; " itself ("2 places: a; b").
        var said = Place(list);
        foreach (var (english, german) in ChangeVerbs)
            said = Regex.Replace(said, @"(?<=^|; )" + Regex.Escape(english), german);
        foreach (var (english, german) in CommandWords)
            said = Regex.Replace(said, @"(?<=^|; )" + Regex.Escape(char.ToLowerInvariant(english[0]) + english[1..]) + @"(?=;|$)", char.ToLowerInvariant(german[0]) + german[1..]);
        return StillEnglish(said) ? null : said;
    }

    private static string? ForAllUsers(string answer)
    {
        var m = Regex.Match(answer, @"^Yes: (\d+) places? in the code changes? things for all users or the computer's own settings(?:, (\d+) different changes)?: (.*?)(?:; and (\d+) more)?\.(?<tail>(?: It (?:reads|writes) .*)?)$", RegexOptions.Singleline);
        if (!m.Success || Changes(m.Groups[3].Value) is not { } changes) return null;
        string tail = m.Groups["tail"].Value
            .Replace(" It reads the SAM and SECURITY hives (local accounts' password hashes, the system's stored secrets)", " Es liest die Strukturen SAM und SECURITY (Kennwort-Hashes der lokalen Konten, die gespeicherten Geheimnisse des Systems)")
            .Replace(" It reads the SAM hive (local accounts' password hashes)", " Es liest die SAM-Struktur (Kennwort-Hashes der lokalen Konten)")
            .Replace(" and can save registry hives to files.", " und kann Registry-Strukturen in Dateien speichern.")
            .Replace(" It writes to the profile new user accounts are copied from (C:\\Users\\Default), so every account created afterwards starts with that change.",
                " Es schreibt in das Profil, das für neue Benutzerkonten kopiert wird (C:\\Users\\Default); jedes danach angelegte Konto beginnt also mit dieser Änderung.")
            .Replace(" It writes to the system account's profile (HKEY_USERS\\.DEFAULT), which the sign-in screen uses.",
                " Es schreibt in das Profil des Systemkontos (HKEY_USERS\\.DEFAULT), das der Anmeldebildschirm verwendet.");
        if (tail.Contains(" It ", StringComparison.Ordinal)) return null;
        return $"Ja: {Stellen(m.Groups[1].Value)} im Code {(m.Groups[1].Value == "1" ? "ändert" : "ändern")} etwas für alle Benutzer oder an den Einstellungen des Computers"
               + (m.Groups[2].Success ? $", {m.Groups[2].Value} verschiedene Änderungen" : "") + ": " + changes
               + (m.Groups[4].Success ? $"; und {m.Groups[4].Value} weitere" : "") + "." + tail;
    }

    // ---- does it go on the internet -----------------------------------------------------------------------

    /// <summary>"evil.example (hidden in the code) and x.invalid": hosts as the answers list them.</summary>
    private static string? HostList(string hosts)
    {
        var said = PlaceList(hosts).Replace(" (hidden in the code)", " (im Code verborgen)", StringComparison.Ordinal);
        return StillEnglish(said) ? null : said;
    }

    private static string? ThroughProgram(string part)
    {
        var pages = Regex.Match(part, @"^it opens (a web page|(\d+) web pages) in your browser$");
        if (pages.Success) return pages.Groups[2].Success ? $"es öffnet {pages.Groups[2].Value} Webseiten im Browser" : "es öffnet eine Webseite im Browser";
        if (!part.StartsWith("it starts ", StringComparison.Ordinal)) return null;
        var programs = part["it starts ".Length..].Split("; and ").Select(p =>
        {
            var m = Regex.Match(p, @"^(?<p>.+?), which (?<w>.+)$");
            string? what = m.Groups["w"].Value switch
            {
                "downloads packages from nuget.org when they're missing" => "das fehlende Pakete von nuget.org herunterlädt",
                "talks to the repository's server" => "das mit dem Server des Repositorys spricht",
                "downloads from the addresses it's given" => "das von den übergebenen Adressen herunterlädt",
                "downloads and installs software" => "das Software herunterlädt und installiert",
                "downloads packages" => "das Pakete herunterlädt",
                "downloads from the internet" => "das aus dem Internet herunterlädt",
                _ => null
            };
            return m.Success && what is not null ? $"{m.Groups["p"].Value}, {what}" : null;
        }).ToList();
        return programs.Any(p => p is null) ? null : "es startet " + string.Join("; und ", programs);
    }

    private static string? Network(string answer)
    {
        var through = Regex.Match(answer, @"^Not itself: no connection of its own\. But (.*)\.$");
        if (through.Success)
        {
            // "it starts a, which …; and b, which …; and it opens 2 web pages in your browser"
            var text = through.Groups[1].Value;
            int pages = text.LastIndexOf("; and it opens ", StringComparison.Ordinal);
            var parts = (pages >= 0 ? new[] { text[..pages], text[(pages + 6)..] } : [text]).Select(ThroughProgram).ToList();
            return parts.Any(p => p is null) ? null : "Nicht selbst: keine eigene Verbindung. Aber " + string.Join("; und ", parts) + ".";
        }

        var sends = Regex.Match(answer, @"^Yes: it sends (?:(?<what>.+?) )?to (?<to>.+?)(?:; and (?<verb>looks up|receives from) (?<n>\d+) more: (?<more>.+))?\.$");
        if (sends.Success && HostList(sends.Groups["to"].Value) is { } to)
        {
            string what = "";
            if (sends.Groups["what"].Success)
            {
                if (ItemList(sends.Groups["what"].Value) is not { } items) return null;
                what = ": " + items;
            }
            string more = "";
            if (sends.Groups["more"].Success)
            {
                if (HostList(sends.Groups["more"].Value) is not { } others) return null;
                bool one = sends.Groups["n"].Value == "1";
                more = sends.Groups["verb"].Value == "looks up"
                    ? $"; und schlägt {sends.Groups["n"].Value} {(one ? "weitere" : "weitere")} nach: {others}"
                    : $"; und empfängt von {sends.Groups["n"].Value} {(one ? "weiteren" : "weiteren")}: {others}";
            }
            return $"Ja: Es sendet an {to}{what}{more}.";
        }

        var looks = Regex.Match(answer, @"^Yes: it looks up (.+); nothing is sent\.$");
        if (looks.Success && HostList(looks.Groups[1].Value) is { } looked) return $"Ja: Es schlägt nach: {looked}; gesendet wird nichts.";

        var connects = Regex.Match(answer, @"^Yes: it connects to (.+?)(; an address written so the source doesn't show it plainly)?\.$");
        if (connects.Success && HostList(connects.Groups[1].Value) is { } hosts)
            return $"Ja: Es verbindet sich mit {hosts}" + (connects.Groups[2].Success ? "; eine Adresse ist so geschrieben, dass der Quelltext sie nicht offen zeigt" : "") + ".";
        return null;
    }

    // ---- is anything hidden -------------------------------------------------------------------------------

    /// <summary>"1 depends on how the app is started (…), 2 on the contents of a file it reads": what each passage depends on.</summary>
    private static string? EachDepends(string each)
    {
        // The groups are joined by ", <count> on ": a decider holds commas of its own, a count followed by "on" it doesn't.
        var groups = Regex.Split(each, @", (?=\d+ on )");
        var said = new List<string>();
        foreach (var group in groups)
        {
            var m = Regex.Match(group, @"^(\d+) (?:depends? on|on) (.+)$");
            if (!m.Success) return null;
            string? who = m.Groups[2].Value switch
            {
                "the scan can't tell what" => "etwas, das der Scan nicht feststellen kann",
                "a pointer handed over while the app runs" => "ein zur Laufzeit übergebener Zeiger",
                "the app itself, while it runs" => "die App selbst, zur Laufzeit",
                "which files are in a folder" => "welche Dateien in einem Ordner liegen",
                var w when Regex.Match(w, @"^whatever is in the file it loads \((.+)\)$") is { Success: true } file
                    => Target(file.Groups[1].Value) is { } place ? $"der Inhalt der Datei, die es lädt ({place})" : null,
                var w => Decider(w)
            };
            if (who is null) return null;
            said.Add($"{m.Groups[1].Value}: {who}");
        }
        return "abhängig von – " + string.Join("; ", said);
    }

    private static string? HiddenAnswer(string answer)
    {
        var m = Regex.Match(answer,
            @"^(?:(?<yes>Yes: (?<n>\d+) passages? (?:is|are) written so the source doesn't show (?:it|them) plainly(?:; the scan worked out (?<d>\d+))?\. Read these first\.)|(?<no>No: nothing is written to be hard to read\.))"
            + @"(?: (?:Besides, )?(?<o>\d+) passages? in the app can't be read in the source by nature(?:: (?<each>.+?))?\.(?: (?<ci>\d+) more in CI\.)?)?"
            + @"(?: For (?<u>\d+) places? the scan didn't find what decides (?:it|them); read (?:it|those) to finish the trace\.)?$", RegexOptions.Singleline);
        if (!m.Success) return null;
        string said = m.Groups["yes"].Success
            ? $"Ja: {Stellen(m.Groups["n"].Value)} {(m.Groups["n"].Value == "1" ? "ist" : "sind")} so geschrieben, dass der Quelltext sie nicht offen zeigt"
              + (m.Groups["d"].Success ? $"; der Scan hat {m.Groups["d"].Value} davon ermittelt" : "") + ". Diese sind zuerst zu lesen."
            : "Nein: Nichts ist so geschrieben, dass es schwer zu lesen wäre.";
        if (m.Groups["o"].Success)
        {
            string each = "";
            if (m.Groups["each"].Success)
            {
                if (EachDepends(m.Groups["each"].Value) is not { } depends) return null;
                each = ": " + depends;
            }
            bool one = m.Groups["o"].Value == "1";
            said += (m.Groups["yes"].Success
                        ? $" Außerdem {(one ? "lässt" : "lassen")} sich {Stellen(m.Groups["o"].Value)} in der App"
                        : $" {Stellen(m.Groups["o"].Value)} in der App {(one ? "lässt" : "lassen")} sich")
                    + " von Natur aus nicht im Quelltext lesen" + each + "."
                    + (m.Groups["ci"].Success ? $" {m.Groups["ci"].Value} weitere in CI." : "");
        }
        if (m.Groups["u"].Success)
            said += $" Bei {Stellen(m.Groups["u"].Value)} hat der Scan nicht gefunden, was darüber entscheidet; diese sind zu lesen, um die Spur zu Ende zu verfolgen.";
        return said;
    }

    // ---- does it step outside C#'s checks -----------------------------------------------------------------

    private static string? ChecksAnswer(string answer)
    {
        var not = Regex.Match(answer, @"^Not in what it uses, but the source declares (\d+) such places? it doesn't use \((.*)\): something it can do, not something it does\.$");
        if (not.Success)
            return $"Nicht in dem, was es verwendet, aber der Quelltext deklariert {Stellen(not.Groups[1].Value)} dieser Art, die es nicht verwendet ({PlaceList(not.Groups[2].Value)}): etwas, das es kann, nicht etwas, das es tut.";

        var yes = Regex.Match(answer, @"^Yes: (.*?)\. (\d+) more (?:is|are) declared but not used in this source \((.*)\)\. " + Regex.Escape(Careful) + "$");
        if (!yes.Success) return null;
        var parts = yes.Groups[1].Value.Split("; ").Select(OutsidePart).ToList();
        if (parts.Any(p => p is null)) return null;
        var said = string.Join("; ", parts);
        bool one = yes.Groups[2].Value == "1";
        return "Ja: " + char.ToUpperInvariant(said[0]) + said[1..] + $". {yes.Groups[2].Value} {(one ? "weitere ist" : "weitere sind")} deklariert, aber in diesem Quelltext nicht verwendet ({PlaceList(yes.Groups[3].Value)}). " + CarefulGerman;
    }

    // ---- does the README say what it changes --------------------------------------------------------------

    private static string? Readme(string answer, IReadOnlyList<Combination> combinations)
    {
        // What follows the first sentence, in the order the scan adds it.
        string rest = answer, tail = "";
        string? Take(string pattern, Func<Match, string?> say)
        {
            var m = Regex.Match(rest, pattern + "$", RegexOptions.Singleline);
            if (!m.Success) return "";
            if (say(m) is not { } said) return null;
            rest = rest[..m.Index];
            tail = said + tail;
            return said;
        }
        string? Things(string list, string sep)
        {
            var items = Regex.Split(list, sep).Select(t => t switch
            {
                "needs administrator rights" or "that it needs administrator rights" => "braucht Administratorrechte",
                "starts other programs" => "startet andere Programme",
                "changes the whole computer" => "ändert den ganzen Computer",
                "talks to other computers" => "spricht mit anderen Computern",
                _ => combinations.FirstOrDefault(c => char.ToLowerInvariant(c.Title[0]) + c.Title[1..] == t)?.TitleDe is { } title ? char.ToLowerInvariant(title[0]) + title[1..] : null
            }).ToList();
            return items.Any(i => i is null) ? null : string.Join("; ", items);
        }
        if (Take(@" The author writes about security in the README's ""([^""]+)"" section \((.+?)\)\.", m => $" Der Autor schreibt über Sicherheit im Abschnitt „{m.Groups[1].Value}“ der README ({m.Groups[2].Value}).") is null) return null;
        if (Take(@" The author writes about security in (\S+?)\.", m => $" Der Autor schreibt über Sicherheit in {m.Groups[1].Value}.") is null) return null;
        if (Take(@" (\d+) more can't be declared away\.", m => $" {m.Groups[1].Value} weitere lassen sich nicht wegerklären.") is null) return null;
        if (Take(@" It could also declare that it ([^.]+)\.", m => Things(m.Groups[1].Value, ", | and ") is { } t ? $" Sie könnte außerdem erklären: {t}." : null) is null) return null;
        if (Take(@" It declares that it ([^.]+), and the findings show the same\.", m => Things(m.Groups[1].Value, ", | and ") is { } t ? $" Sie erklärt: {t}; die Befunde zeigen dasselbe." : null) is null) return null;

        // "the 6 combinations of findings: a; b; c; and that it needs administrator rights"
        string? Named(string must)
        {
            var counted = Regex.Match(must, @"^(?:the one combination of findings|the (?<all>\d+) combinations of findings|(?<some>\d+) of the combinations of findings): (?<list>.+?)(?<admin>; and that it needs administrator rights)?$");
            if (counted.Success)
                return Things(counted.Groups["list"].Value, "; ") is not { } list ? null
                    : (counted.Groups["all"].Success ? $"die {counted.Groups["all"].Value} Kombinationen von Befunden"
                        : counted.Groups["some"].Success ? $"{counted.Groups["some"].Value} der Kombinationen von Befunden" : "die eine Kombination von Befunden")
                      + ": " + list + (counted.Groups["admin"].Success ? "; und dass es Administratorrechte braucht" : "");
            return must.StartsWith("that it ", StringComparison.Ordinal) ? Things(must["that it ".Length..], " and ") : null;
        }

        string section = $" in a \"{Combined.SectionHeading}\" section";
        string? first = rest switch
        {
            "Nothing it must declare." => "Nichts, was sie erklären muss.",
            "Nothing here a README could declare." => "Hier gibt es nichts, was eine README erklären könnte.",
            _ => null
        };
        if (first is null)
        {
            var m = Regex.Match(rest, @"^No: the README doesn't declare (?<must>.+)" + Regex.Escape(section) + @"\.$");
            if (!m.Success) m = Regex.Match(rest, @"^No: the README doesn't declare," + Regex.Escape(section) + @", (?<must>.+)\.$");
            if (m.Success && Named(m.Groups["must"].Value) is { } must) first = $"Nein: Die README erklärt in einem Abschnitt „{Combined.SectionHeading}“ nicht: {must}.";
        }
        if (first is null)
        {
            var m = Regex.Match(rest, @"^No: the repo has no README(?: to declare (?<a>.+)|\. It could declare (?<b>.+))\.$");
            if (m.Success && Named(m.Groups["a"].Success ? m.Groups["a"].Value : m.Groups["b"].Value) is { } must) first = $"Nein: Das Repo hat keine README. Sie könnte erklären: {must}.";
        }
        if (first is null)
        {
            var m = Regex.Match(rest, @"^Yes, for (?:the one thing|both things|all (?<n>\d+) things) a README should declare\.(?<gaps> Some lines don't name everything the code does\.)? " + Regex.Escape(Combined.DeclaredIsNotSafe) + "$");
            if (m.Success)
                first = "Ja, für " + (m.Groups["n"].Success ? $"alle {m.Groups["n"].Value} Punkte" : rest.Contains("both things") ? "beide Punkte" : "den einen Punkt") + ", die eine README erklären sollte."
                        + (m.Groups["gaps"].Success ? " Manche Zeilen nennen nicht alles, was der Code tut." : "") + " " + DeclaredIsNotSafe;
        }
        if (first is null)
        {
            var m = Regex.Match(rest, @"^Partly: (\d+) of (\d+) things a README should declare are declared, but not (?<must>.+)\.$");
            if (m.Success && Named(m.Groups["must"].Value) is { } must)
                first = $"Teilweise: {m.Groups[1].Value} von {m.Groups[2].Value} Punkten, die eine README erklären sollte, sind erklärt, aber nicht: {must}.";
        }
        return first is null ? null : first + tail;
    }
}
