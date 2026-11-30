using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace RepoLegibility.Core;

/// <summary>
/// The finding cards in German: what a finding does, who decides it, how the scan came to it, and its notes.
/// The scan writes these as English sentences; each sentence the scan can write stands in the tables below
/// beside its German form, with holes for the names, numbers and places it carries. A sentence with no
/// German form stays English as a whole: a line is in one language, never half.
/// </summary>
public static partial class German
{
    /// <summary>What a finding does, in German; null where the sentence has no German form.</summary>
    public static string? Summary(string summary) => Say(summary);

    /// <summary>How the scan came to its verdict, in German; null where the sentence has no German form.</summary>
    public static string? Reason(string reason) => Say(reason);

    /// <summary>A note on a finding, in German; null where the sentence has no German form.</summary>
    public static string? CardNote(string note) => Note(note) ?? Say(note);

    /// <summary>A line of what the scan didn't cover, in German; null where it has no German form.</summary>
    public static string? NotCovered(string line) => Say(line);

    /// <summary>"https://x.invalid (assembled, hidden in the code)": the mark behind an address in the facts.</summary>
    public static string EndpointMark(string display) => display
        .Replace(" (decoded, hidden in the code)", " (dekodiert, im Code verborgen)", StringComparison.Ordinal)
        .Replace(" (assembled, hidden in the code)", " (zusammengesetzt, im Code verborgen)", StringComparison.Ordinal)
        .Replace(" (opened in the browser)", " (im Browser geöffnet)", StringComparison.Ordinal);

    /// <summary>What reflection can reach, in German; null where the sentence has no German form.</summary>
    public static string? LooksInside(string text) => Say(text);

    /// <summary>A target in German; null where a part of it has no German form.</summary>
    public static string? Target(string target) => Place(target) is var said && StillEnglish(said) ? null : said;

    /// <summary>
    /// Who decides, in German. The line names up to three deciders joined by "; and": each is said on its own,
    /// and the reader is addressed as "Sie".
    /// </summary>
    public static string? Who(string who)
    {
        if (Say(who) is { } whole) return whole;
        var m = Regex.Match(who, @"^(?<list>.*?)(?: \((?<n>\d+) of the calls the scan couldn't trace\))?\.$", RegexOptions.Singleline);
        if (!m.Success) return null;
        var parts = m.Groups["list"].Value.Split("; and ").Select((p, i) => Decider(i == 0 ? char.ToLowerInvariant(p[0]) + p[1..] : p)).ToList();
        if (parts.Any(p => p is null)) return null;
        var line = string.Join("; und ", parts);
        if (m.Groups["n"].Success) line += $" ({m.Groups["n"].Value} der Aufrufe konnte der Scan nicht verfolgen)";
        return char.ToUpperInvariant(line[0]) + line[1..] + ".";
    }

    /// <summary>One decider in the middle of a sentence: "how the app is started (its command line or environment)".</summary>
    public static string? DeciderPhrase(string part) => Decider(part);

    /// <summary>"the Windows user name and the computer name": what a request sends along.</summary>
    public static string? SentItems(string items) => ItemList(items);

    private static readonly Dictionary<string, string> WaysToDecide = new(StringComparer.Ordinal)
    {
        ["a file or folder you pick"] = "eine ausgewählte Datei oder einen ausgewählten Ordner",
        ["files you drop onto the window"] = "auf das Fenster gezogene Dateien",
        ["what you type"] = "Ihre Eingabe",
        ["what you type or pick in the app"] = "Ihre Eingabe oder Auswahl in der App",
    };

    private static string? Decider(string part)
    {
        switch (part)
        {
            case "a server on the internet: what happens is decided outside your computer": return "ein Server im Internet: Was geschieht, wird außerhalb Ihres Computers entschieden";
            case "the app's settings, which you can change in the app or in its settings file": return "die Einstellungen der App, die Sie in der App oder in ihrer Einstellungsdatei ändern können";
            case "how the app is started (its command line or environment)": return "wie die App gestartet wird (Kommandozeile oder Umgebung)";
            case "which files are in a folder when it runs": return "welche Dateien zur Laufzeit in einem Ordner liegen";
            case "the contents of a file it reads": return "der Inhalt einer Datei, die es liest";
            case "a value in the registry": return "ein Wert in der Registry";
            case "the code that calls it; see its calls": return "der aufrufende Code; siehe die Aufrufe";
        }
        var settings = Regex.Match(part, @"^the app's settings, which you can change in the app or in its settings file \((.+)\)$");
        if (settings.Success) return $"die Einstellungen der App, die Sie in der App oder in ihrer Einstellungsdatei ({settings.Groups[1].Value}) ändern können";
        var list = Regex.Match(part, @"^you, by what you pick in a list in the app \((.+)\)$");
        if (list.Success) return $"Sie, durch Ihre Auswahl in einer Liste der App ({list.Groups[1].Value})";
        var values = Regex.Match(part, @"^one of (\d+) values written in the source; which one, the app picks while it runs$");
        if (values.Success) return $"einer von {values.Groups[1].Value} Werten im Quelltext; welchen, wählt die App zur Laufzeit";
        if (part.StartsWith("you, through ", StringComparison.Ordinal))
        {
            // "a, b or c": the ways are fixed phrases, so they are found whole, longest first.
            var rest = part["you, through ".Length..];
            var found = new List<string>();
            while (rest.Length > 0)
            {
                var way = WaysToDecide.Keys.OrderByDescending(k => k.Length).FirstOrDefault(k => rest.StartsWith(k, StringComparison.Ordinal));
                if (way is null) return null;
                found.Add(WaysToDecide[way]);
                rest = rest[way.Length..];
                if (rest.StartsWith(", ", StringComparison.Ordinal)) rest = rest[2..];
                else if (rest.StartsWith(" or ", StringComparison.Ordinal)) rest = rest[4..];
                else if (rest.Length > 0) return null;
            }
            return "Sie, über " + Oder(found);
        }
        return null;
    }

    // ---- the ways a value is hidden, commands, components, lists -----------------------------------------

    private static readonly Dictionary<string, string> Hidden = new(StringComparer.Ordinal)
    {
        ["decoded from Base64 at run time"] = "zur Laufzeit aus Base64 dekodiert",
        ["turned from bytes into text at run time"] = "zur Laufzeit aus Bytes in Text umgewandelt",
        ["built from character codes"] = "aus Zeichencodes aufgebaut",
        ["changed with XOR"] = "mit XOR verändert",
        ["reversed at run time"] = "zur Laufzeit umgekehrt",
        ["decrypted at run time"] = "zur Laufzeit entschlüsselt",
        ["assembled from short fragments"] = "aus kurzen Fragmenten zusammengesetzt",
        ["encoded PowerShell"] = "kodiertes PowerShell",
    };

    /// <summary>"decoded from Base64 at run time, built from character codes" in German; null where a way has no German form.</summary>
    public static string? How(string how)
    {
        var ways = how.Split(", ").Select(w => Hidden.GetValueOrDefault(w)).ToList();
        return ways.Any(w => w is null) ? null : string.Join(", ", ways);
    }

    private static readonly Dictionary<string, string> CommandWords = new(StringComparer.Ordinal)
    {
        ["Downloads a script and runs it straight away"] = "Lädt ein Skript herunter und führt es sofort aus",
        ["Runs text as PowerShell code"] = "Führt Text als PowerShell-Code aus",
        ["Turns off Windows Firewall"] = "Schaltet die Windows-Firewall aus",
        ["Turns off Windows Firewall for all profiles"] = "Schaltet die Windows-Firewall für alle Profile aus",
        ["Adds a Windows Firewall rule"] = "Fügt eine Regel der Windows-Firewall hinzu",
        ["Adds a Microsoft Defender exclusion, so Defender stops scanning there"] = "Fügt eine Ausnahme für Microsoft Defender hinzu, sodass Defender dort nicht mehr prüft",
        ["Turns off part of Microsoft Defender"] = "Schaltet einen Teil von Microsoft Defender aus",
        ["Deletes Volume Shadow Copies (restore points and previous versions)"] = "Löscht Volumeschattenkopien (Wiederherstellungspunkte und Vorgängerversionen)",
        ["Turns off Windows recovery at boot"] = "Schaltet die Windows-Wiederherstellung beim Start aus",
        ["Changes the Windows boot configuration"] = "Ändert die Windows-Startkonfiguration",
        ["Creates a scheduled task"] = "Legt eine geplante Aufgabe an",
        ["Adds a program that starts with Windows"] = "Fügt ein Programm hinzu, das mit Windows startet",
        ["Changes the registry"] = "Ändert die Registry",
        ["Gives everyone access to a file or folder"] = "Gibt allen Zugriff auf eine Datei oder einen Ordner",
        ["Takes ownership of files"] = "Übernimmt den Besitz von Dateien",
        ["Clears a Windows event log"] = "Leert ein Windows-Ereignisprotokoll",
        ["Adds a user to the administrators group"] = "Fügt einen Benutzer zur Administratorengruppe hinzu",
        ["Adds a Windows user account"] = "Legt ein Windows-Benutzerkonto an",
        ["Creates or changes a Windows service"] = "Legt einen Windows-Dienst an oder ändert ihn",
        ["Stops or removes a Windows service"] = "Stoppt oder entfernt einen Windows-Dienst",
        ["Shuts down or restarts the computer"] = "Fährt den Computer herunter oder startet ihn neu",
        ["Turns off Windows auditing"] = "Schaltet die Windows-Überwachung (Auditing) aus",
    };

    private static readonly Dictionary<string, string> Components = new(StringComparer.Ordinal)
    {
        ["Windows Firewall"] = "Windows-Firewall",
        ["Task Scheduler"] = "Aufgabenplanung",
        ["Windows' spell checker"] = "die Rechtschreibprüfung von Windows",
        ["shortcut files (.lnk)"] = "Verknüpfungsdateien (.lnk)",
        ["Explorer's copy, move and delete (IFileOperation)"] = "Kopieren, Verschieben und Löschen des Explorers (IFileOperation)",
        ["a COM object saved to or loaded from a file (IPersistFile)"] = "ein COM-Objekt, das in eine Datei gespeichert oder aus ihr geladen wird (IPersistFile)",
        ["WMI"] = "WMI",
    };

    private static readonly Dictionary<string, string> Items = new(StringComparer.Ordinal)
    {
        ["raw pointers"] = "rohe Zeiger",
        ["pinned memory (fixed)"] = "fixierten Speicher (fixed)",
        ["stack memory (stackalloc)"] = "Stapelspeicher (stackalloc)",
        ["function pointers (delegate*)"] = "Funktionszeiger (delegate*)",
        ["the Windows user name"] = "der Windows-Benutzername",
        ["the computer name"] = "der Computername",
        ["the contents of a file"] = "der Inhalt einer Datei",
        ["values from the registry"] = "Werte aus der Registry",
        ["the list of running programs"] = "die Liste der laufenden Programme",
        ["network adapter details"] = "Details der Netzwerkadapter",
        ["a password or credential"] = "ein Kennwort oder Anmeldedaten",
    };

    /// <summary>"a, b and c" from fixed items; null where one has no German form.</summary>
    private static string? ItemList(string list)
    {
        var items = Regex.Split(list, @", | and ").Select(i => Items.GetValueOrDefault(i)).ToList();
        if (items.Any(i => i is null)) return null;
        return items.Count == 1 ? items[0] : string.Join(", ", items.Take(items.Count - 1)) + " und " + items[^1];
    }

    /// <summary>"2 run time, 1 clear" as the cards count their calls.</summary>
    private static string? Counts(string counts)
    {
        var parts = counts.Split(", ").Select(c =>
        {
            var m = Regex.Match(c, @"^(\d+) (clear|run time|untraced|obscured|opaque)$");
            return m.Success ? m.Groups[1].Value + " " + (m.Groups[2].Value switch
            {
                "clear" => "klar", "run time" => "Laufzeit", "untraced" => "nicht verfolgt", "obscured" => "verschleiert", _ => "undurchsichtig"
            }) : null;
        }).ToList();
        return parts.Any(p => p is null) ? null : string.Join(", ", parts);
    }

    // ---- the engine --------------------------------------------------------------------------------------

    private sealed class Form
    {
        public required Regex Pattern { get; init; }
        public required string German { get; init; }
        public required string[] Holes { get; init; }
        public required int Fixed { get; init; }
    }

    private static readonly Regex Hole = new(@"\{([a-z])(\d?)\}", RegexOptions.Compiled);

    private static List<Form> Read(string table)
    {
        var forms = new List<Form>();
        foreach (var raw in table.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            int at = line.IndexOf(" ⇒ ", StringComparison.Ordinal);
            if (at < 0 || line.StartsWith('#')) continue;
            forms.Add(Make(line[..at], line[(at + 3)..]));
        }
        // The form with the most fixed text first, so the more exact sentence is tried before the more general one.
        return forms.OrderByDescending(f => f.Fixed).ToList();
    }

    private static Form Make(string english, string german)
    {
        var pattern = new StringBuilder("^");
        var holes = new List<string>();
        int last = 0, fixedText = 0;
        foreach (Match h in Hole.Matches(english))
        {
            pattern.Append(Regex.Escape(english[last..h.Index]));
            fixedText += h.Index - last;
            holes.Add(h.Groups[1].Value + h.Groups[2].Value);
            pattern.Append(h.Groups[1].Value == "n" ? @"(\d[\d,.  ]*?)" : "(.+?)");
            last = h.Index + h.Length;
        }
        pattern.Append(Regex.Escape(english[last..])).Append('$');
        fixedText += english.Length - last;
        return new Form { Pattern = new Regex(pattern.ToString(), RegexOptions.Compiled | RegexOptions.Singleline), German = german, Holes = holes.ToArray(), Fixed = fixedText };
    }

    private static readonly Lazy<List<Form>> Sentences = new(() =>
    {
        var forms = Read(SentenceTable);
        // "Writes files through Save and 2 more helpers, from 5 calls.": one form for each thing a helper chain does.
        foreach (var (en, de) in new[] { ("Writes files", "Schreibt Dateien"), ("Reads files", "Liest Dateien"), ("Deletes files", "Löscht Dateien"),
                     ("Lists folders", "Listet Ordner auf"), ("Sends requests", "Sendet Anfragen"), ("Opens connections", "Öffnet Verbindungen"), ("Acts", "Handelt") })
        {
            forms.Add(Make(en + " through {x}, from {n} calls.", de + " über {x}, aus {n} Aufrufen."));
            forms.Add(Make(en + " through {x} and {n} more helper, from {n2} calls.", de + " über {x} und {n} weitere Hilfsmethode, aus {n2} Aufrufen."));
            forms.Add(Make(en + " through {x} and {n} more helpers, from {n2} calls.", de + " über {x} und {n} weitere Hilfsmethoden, aus {n2} Aufrufen."));
        }
        return forms.OrderByDescending(f => f.Fixed).ToList();
    });

    private static readonly Lazy<List<Form>> Clauses = new(() => Read(ClauseTable));

    private static readonly ConcurrentDictionary<string, string?> Said = new(StringComparer.Ordinal);

    /// <summary>One or more sentences in German; null where any of them has no German form.</summary>
    private static string? Say(string text) => text.Length == 0 ? text : Said.GetOrAdd(text, t => Say(t, 0));

    private static string? Say(string text, int depth)
    {
        if (depth > 6) return null;
        if (Whole(text, depth) is { } whole) return whole;
        // Several sentences: each said on its own, split where both sides have a German form.
        for (int i = text.IndexOf(". ", StringComparison.Ordinal); i >= 0; i = text.IndexOf(". ", i + 1, StringComparison.Ordinal))
        {
            if (Whole(text[..(i + 1)], depth + 1) is not { } left) continue;
            if (Say(text[(i + 2)..], depth + 1) is not { } right) continue;
            return left + " " + right;
        }
        return null;
    }

    private static string? Whole(string text, int depth)
    {
        // What follows a summary's semicolon or colon, said once for all summaries.
        var unused = Regex.Match(text, @"^(.*); not used in this source\.$", RegexOptions.Singleline);
        if (unused.Success && Whole(unused.Groups[1].Value + ".", depth + 1) is { } used)
            return used[..^1] + "; in diesem Quelltext nicht verwendet.";
        var counted = Regex.Match(text, @"^(.*): (\d+) calls(?: in (.+))?\.$", RegexOptions.Singleline);
        if (counted.Success && Whole(counted.Groups[1].Value + ".", depth + 1) is { } checks)
            return checks[..^1] + $": {counted.Groups[2].Value} Aufrufe" + (counted.Groups[3].Success ? " in " + counted.Groups[3].Value : "") + ".";

        foreach (var form in Sentences.Value)
            if (form.Pattern.Match(text) is { Success: true } m && Fill(form, m, depth) is { } said) return said;
        return null;
    }

    private static string? Clause(string text, int depth)
    {
        foreach (var form in Clauses.Value)
            if (form.Pattern.Match(text) is { Success: true } m && Fill(form, m, depth) is { } said) return said;
        return Target(text);
    }

    private static string? Fill(Form form, Match m, int depth)
    {
        var said = form.German;
        for (int i = 0; i < form.Holes.Length; i++)
        {
            var value = m.Groups[i + 1].Value;
            string? german = form.Holes[i][0] switch
            {
                'p' => Target(value),
                's' => Say(value, depth + 1),
                'u' => Clause(value, depth + 1),
                'h' => How(value),
                'c' => CommandWords.GetValueOrDefault(value),
                'w' => Components.GetValueOrDefault(value) ?? (Regex.IsMatch(value, @"^[\w.-]+$") ? value : null),
                'i' => ItemList(value),
                'k' => Counts(value),
                'l' => Regex.Replace(value, @" and (\d+) more$", " und $1 weitere"),
                _ => value
            };
            if (german is null) return null;
            said = said.Replace("{" + form.Holes[i] + "}", german, StringComparison.Ordinal);
        }
        return said;
    }

    private const string SentenceTable = """
# English ⇒ German. Holes: {x} verbatim, {n} number, {p} place, {s} sentence(s), {u} clause, {h} how hidden,
# {c} command words, {l} list of names, {i} list of items, {w} a Windows component, {k} call counts.
# ---- summaries: files
Writes a file: {p}. ⇒ Schreibt eine Datei: {p}.
Reads a file: {p}. ⇒ Liest eine Datei: {p}.
Deletes: {p}. ⇒ Löscht: {p}.
Creates a folder: {p}. ⇒ Legt einen Ordner an: {p}.
Lists the contents of: {p}. ⇒ Listet den Inhalt auf von: {p}.
Reads a file's size or dates: {p}. ⇒ Liest Größe oder Datumsangaben einer Datei: {p}.
Copies or moves a file to: {p}. ⇒ Kopiert oder verschiebt eine Datei nach: {p}.
Watches a folder for changes: {p}. ⇒ Überwacht einen Ordner auf Änderungen: {p}.
Watches a folder for changes: not determined. ⇒ Überwacht einen Ordner auf Änderungen: nicht ermittelt.
Plays a media file: {p}. ⇒ Spielt eine Mediendatei ab: {p}.
Downloads and plays media from {p}. ⇒ Lädt Medien herunter und spielt sie ab, von: {p}.
# ---- summaries: registry
Sets a registry value: {p}. ⇒ Setzt einen Registry-Wert: {p}.
Reads a registry value: {p}. ⇒ Liest einen Registry-Wert: {p}.
Creates or opens a registry key: {p}. ⇒ Legt einen Registry-Schlüssel an oder öffnet ihn: {p}.
Deletes a registry value: {p}. ⇒ Löscht einen Registry-Wert: {p}.
Deletes a registry key: {p}. ⇒ Löscht einen Registry-Schlüssel: {p}.
Lists a registry key: {p}. ⇒ Listet einen Registry-Schlüssel auf: {p}.
Opens a registry key: {p}. ⇒ Öffnet einen Registry-Schlüssel: {p}.
# ---- summaries: network
Sends a web request to {p}. ⇒ Sendet eine Webanfrage an: {p}.
Sends a request to {p}. ⇒ Sendet eine Anfrage an: {p}.
Downloads from {p}. ⇒ Lädt herunter von: {p}.
Downloads a file from {p}. ⇒ Lädt eine Datei herunter von: {p}.
Uploads to {p}. ⇒ Lädt hoch nach: {p}.
Sends data (POST) to {p}. ⇒ Sendet Daten (POST) an: {p}.
Sends data (PUT/PATCH) to {p}. ⇒ Sendet Daten (PUT/PATCH) an: {p}.
Sends a DELETE to {p}. ⇒ Sendet ein DELETE an: {p}.
Opens a network connection to {p}. ⇒ Öffnet eine Netzwerkverbindung zu: {p}.
Sends e-mail through {p}. ⇒ Sendet E-Mail über: {p}.
Looks up the address of {p}. ⇒ Schlägt die Adresse nach von: {p}.
Looks up this computer's own IP addresses. ⇒ Schlägt die eigenen IP-Adressen dieses Computers nach.
Pings hosts on the network. ⇒ Pingt Hosts im Netz an.
Accepts HTTP connections: {p}. ⇒ Nimmt HTTP-Verbindungen an: {p}.
Accepts network connections: {p}. ⇒ Nimmt Netzwerkverbindungen an: {p}.
Runs a web server: {p}. ⇒ Betreibt einen Webserver: {p}.
Opens {p} in the browser. ⇒ Öffnet im Browser: {p}.
Opens web pages on {p} in the browser. ⇒ Öffnet im Browser Webseiten auf: {p}.
Opens a web address in the browser: {p}. ⇒ Öffnet eine Webadresse im Browser: {p}.
Connects to a database: {p}. ⇒ Verbindet sich mit einer Datenbank: {p}.
# ---- summaries: programs and rights
Starts {p}. ⇒ Startet: {p}.
Starts the app itself again ({p}). ⇒ Startet die App selbst erneut ({p}).
Opens the {p} in Explorer. ⇒ Öffnet im Explorer: {p}.
Opens {p} with the program Windows has for it. ⇒ Öffnet mit dem Programm, das Windows dafür hat: {p}.
Hands a value to Windows to open. ⇒ Übergibt einen Wert an Windows zum Öffnen.
Hands a setting to Windows to open. ⇒ Übergibt eine Einstellung an Windows zum Öffnen.
Starts {p} as administrator (the app already runs as administrator, so Windows doesn't ask again). ⇒ Startet als Administrator: {p} (die App läuft bereits als Administrator, Windows fragt also nicht erneut).
Starts {p} as administrator (Windows asks the user). ⇒ Startet als Administrator: {p} (Windows fragt den Benutzer).
{c}: starts {p} as administrator (the app already runs as administrator, so Windows doesn't ask again). ⇒ {c}: startet als Administrator: {p} (die App läuft bereits als Administrator, Windows fragt also nicht erneut).
{c}: starts {p} as administrator (Windows asks the user). ⇒ {c}: startet als Administrator: {p} (Windows fragt den Benutzer).
{c}: starts {p}. ⇒ {c}: startet {p}.
Always runs as administrator: Windows asks for elevation on every start. ⇒ Läuft immer als Administrator: Windows fragt bei jedem Start nach erhöhten Rechten.
Runs as administrator whenever the user is one. ⇒ Läuft als Administrator, wann immer der Benutzer einer ist.
Checks whether it runs as administrator. ⇒ Prüft, ob es als Administrator läuft.
Signs in to the proxy with the current user's Windows login. ⇒ Meldet sich beim Proxy mit der Windows-Anmeldung des aktuellen Benutzers an.
Signs in to {p} with the current user's Windows login. ⇒ Meldet sich mit der Windows-Anmeldung des aktuellen Benutzers an bei: {p}.
Sends the current user's Windows login to the server. ⇒ Sendet die Windows-Anmeldung des aktuellen Benutzers an den Server.
Starts a process as another Windows account. ⇒ Startet einen Prozess unter einem anderen Windows-Konto.
Acts as another Windows account. ⇒ Handelt als ein anderes Windows-Konto.
Protects a secret with Windows DPAPI. ⇒ Schützt ein Geheimnis mit Windows DPAPI.
Reads a secret protected with Windows DPAPI. ⇒ Liest ein mit Windows DPAPI geschütztes Geheimnis.
Runs as a Windows service; the account is set when it's installed. ⇒ Läuft als Windows-Dienst; das Konto wird bei der Installation festgelegt.
Controls the Windows service {x}. ⇒ Steuert den Windows-Dienst {x}.
Writes to the Windows event log. ⇒ Schreibt in das Windows-Ereignisprotokoll.
Uses WMI: {x}. ⇒ Verwendet WMI: {x}.
Puts data on the clipboard. ⇒ Legt Daten in die Zwischenablage.
Reads the clipboard. ⇒ Liest die Zwischenablage.
# ---- summaries: PowerShell, build, CI
Runs PowerShell inside the app. ⇒ Führt PowerShell innerhalb der App aus.
Runs PowerShell inside the app, not as a program of its own. ⇒ Führt PowerShell innerhalb der App aus, nicht als eigenes Programm.
Runs an encoded PowerShell command: the command can't be read in the source. ⇒ Führt einen kodierten PowerShell-Befehl aus: Der Befehl lässt sich im Quelltext nicht lesen.
Runs an encoded PowerShell command. ⇒ Führt einen kodierten PowerShell-Befehl aus.
Runs a PowerShell script the scan couldn't read. ⇒ Führt ein PowerShell-Skript aus, das der Scan nicht lesen konnte.
Runs a command in CI. ⇒ Führt einen Befehl in CI aus.
{c} in CI. ⇒ {c}, in CI.
{c} during the build (target {x}). ⇒ {c}, beim Build (Target {x}).
{c} during the build. ⇒ {c}, beim Build.
{c}. ⇒ {c}.
Downloads a script and runs it during the build. ⇒ Lädt beim Build ein Skript herunter und führt es aus.
Runs C# written inside the build file during the build. ⇒ Führt beim Build C# aus, das in der Build-Datei steht.
Downloads a file during the build. ⇒ Lädt beim Build eine Datei herunter.
Imports build logic from outside the repo. ⇒ Importiert Build-Logik von außerhalb des Repos.
Downloads code and runs it straight away. ⇒ Lädt Code herunter und führt ihn sofort aus.
Runs or decodes an encoded command. ⇒ Führt einen kodierten Befehl aus oder dekodiert ihn.
Runs an encoded command. ⇒ Führt einen kodierten Befehl aus.
Uses the GitHub action {x}. ⇒ Verwendet die GitHub-Action {x}.
Uses the third-party action {x}. ⇒ Verwendet die Action eines Dritten: {x}.
Uses the CI secret {x}. ⇒ Verwendet das CI-Secret {x}.
# ---- summaries: credentials and secrets
Creates a credential with a user name and password. ⇒ Erzeugt Anmeldedaten mit Benutzername und Kennwort.
Logs in to the proxy with a user name and password. ⇒ Meldet sich beim Proxy mit Benutzername und Kennwort an.
Logs in to a service with a user name and password. ⇒ Meldet sich bei einem Dienst mit Benutzername und Kennwort an.
A password is written in the code. ⇒ Ein Kennwort steht im Code.
A password is written in the repo. ⇒ Ein Kennwort steht im Repo.
A database password is written in the code. ⇒ Ein Datenbankkennwort steht im Code.
A database password is written in the repo. ⇒ Ein Datenbankkennwort steht im Repo.
An API key ({x}) is written in the code. ⇒ Ein API-Schlüssel ({x}) steht im Code.
An API key ({x}) is written in the repo. ⇒ Ein API-Schlüssel ({x}) steht im Repo.
# ---- summaries: code that isn't in the source
Creates a COM object by its class ID. ⇒ Erzeugt ein COM-Objekt über seine Klassen-ID.
Creates a COM object named at run time. ⇒ Erzeugt ein zur Laufzeit benanntes COM-Objekt.
Calls native code through a function pointer. ⇒ Ruft nativen Code über einen Funktionszeiger auf.
Generates code at run time. ⇒ Erzeugt Code zur Laufzeit.
Turns an expression tree into code at run time. ⇒ Macht zur Laufzeit aus einem Ausdrucksbaum Code.
Compiles code at run time. ⇒ Kompiliert Code zur Laufzeit.
Loads code: {p}. ⇒ Lädt Code: {p}.
Looks up the COM type for {w} ({x}). ⇒ Schlägt den COM-Typ nach für: {w} ({x}).
Asks a COM object for another of its interfaces. ⇒ Fragt ein COM-Objekt nach einer weiteren seiner Schnittstellen.
Creates the COM object {x}: {w}. ⇒ Erzeugt das COM-Objekt {x}: {w}.
Creates the COM object {x}. ⇒ Erzeugt das COM-Objekt {x}.
Declares the COM class {x} and uses it. ⇒ Deklariert die COM-Klasse {x} und verwendet sie.
Declares the COM interface {x} and uses it. ⇒ Deklariert die COM-Schnittstelle {x} und verwendet sie.
Declares the COM class {x}. ⇒ Deklariert die COM-Klasse {x}.
Declares the COM interface {x}. ⇒ Deklariert die COM-Schnittstelle {x}.
Declares the COM class {x} of {w}. ⇒ Deklariert die COM-Klasse {x} ({w}).
Declares the COM interface {x} of {w}. ⇒ Deklariert die COM-Schnittstelle {x} ({w}).
Drives {w} through COM (interface {x}, declared here). ⇒ Steuert über COM: {w} (Schnittstelle {x}, hier deklariert).
Drives {w} through COM ({x}). ⇒ Steuert über COM: {w} ({x}).
Hand-written COM plumbing: {x} wraps COM objects itself (ComWrappers). ⇒ Handgeschriebene COM-Anbindung: {x} kapselt COM-Objekte selbst (ComWrappers).
Hands a .NET object out as a COM pointer. ⇒ Gibt ein .NET-Objekt als COM-Zeiger heraus.
Offers the app's own class {x} to COM callers. ⇒ Bietet die eigene Klasse {x} der App COM-Aufrufern an.
Takes a COM object from a raw pointer. ⇒ Übernimmt ein COM-Objekt aus einem rohen Zeiger.
Holds {n} characters of Base64 data and decodes it. ⇒ Enthält {n} Zeichen Base64-Daten und dekodiert sie.
Holds {n} characters of Base64 data. ⇒ Enthält {n} Zeichen Base64-Daten.
Holds {n} bytes of binary data in the code. ⇒ Enthält {n} Bytes Binärdaten im Code.
Calls the native function {x} in {x2}. ⇒ Ruft die native Funktion {x} in {x2} auf.
Declares the native function {x} in {x2}; not called in this source. ⇒ Deklariert die native Funktion {x} in {x2}; in diesem Quelltext nicht aufgerufen.
Declares {n} native functions in {x}; all are called. ⇒ Deklariert {n} native Funktionen in {x}; alle werden aufgerufen.
Declares {n} native functions in {x}; none is called in this source. ⇒ Deklariert {n} native Funktionen in {x}; keine wird in diesem Quelltext aufgerufen.
Declares {n} native functions in {x}; {n2} not called in this source. ⇒ Deklariert {n} native Funktionen in {x}; {n2} in diesem Quelltext nicht aufgerufen.
Creates an instance of {x} by name. ⇒ Erzeugt eine Instanz von {x} über den Namen.
Creates an object of {p}. ⇒ Erzeugt ein Objekt: {p}.
Creates an object of a type chosen at run time. ⇒ Erzeugt ein Objekt eines zur Laufzeit gewählten Typs.
Looks up a property of {x} by name (one of {n} names written in the source). ⇒ Schlägt eine Eigenschaft von {x} über den Namen nach (einer von {n} Namen im Quelltext).
Looks up a property of {x} by name. ⇒ Schlägt eine Eigenschaft von {x} über den Namen nach.
Looks up the member {x} by name. ⇒ Schlägt das Mitglied {x} über den Namen nach.
Looks up the type {x} by name. ⇒ Schlägt den Typ {x} über den Namen nach.
Looks up a member by a name computed at run time. ⇒ Schlägt ein Mitglied über einen zur Laufzeit berechneten Namen nach.
Looks up a type by a name computed at run time. ⇒ Schlägt einen Typ über einen zur Laufzeit berechneten Namen nach.
# ---- summaries: memory
Reinterprets memory without C#'s type check. ⇒ Deutet Speicher ohne die Typprüfung von C# um.
Builds a span without C#'s bounds check. ⇒ Baut einen Span ohne die Bereichsprüfung von C#.
Reaches memory without C#'s bounds check. ⇒ Greift ohne die Bereichsprüfung von C# auf Speicher zu.
Uses memory that wasn't cleared first. ⇒ Verwendet Speicher, der vorher nicht gelöscht wurde.
Reaches into a collection's internal storage. ⇒ Greift in den internen Speicher einer Sammlung.
Works on memory without C#'s type and bounds checks. ⇒ Arbeitet auf Speicher ohne die Typ- und Bereichsprüfungen von C#.
Works on memory outside C#'s checks. ⇒ Arbeitet auf Speicher außerhalb der C#-Prüfungen.
Imports {x}'s methods by bare name, so its calls aren't listed one by one. ⇒ Importiert die Methoden von {x} mit bloßem Namen; ihre Aufrufe sind daher nicht einzeln aufgeführt.
Unsafe code: C#'s memory checks are off here. ⇒ Unsafe-Code: Die Speicherprüfungen von C# sind hier aus.
Unsafe code: uses {i}. ⇒ Unsafe-Code: verwendet {i}.
The whole type {x} is marked unsafe: C#'s memory checks are off in it. ⇒ Der ganze Typ {x} ist als unsafe markiert: Die Speicherprüfungen von C# sind darin aus.
The whole type {x} is marked unsafe: C#'s memory checks are off in it; it uses {i}. ⇒ Der ganze Typ {x} ist als unsafe markiert: Die Speicherprüfungen von C# sind darin aus; er verwendet {i}.
# ---- who decides (whole lines)
The scan couldn't tell: the trace stopped before it found out. ⇒ Der Scan konnte es nicht feststellen: Die Spur endete, bevor er es herausfand.
The app itself, while it runs; the scan can't tell from what. ⇒ Die App selbst, zur Laufzeit; woraus, kann der Scan nicht feststellen.
A pointer handed over while the app runs; the source can't say which component is behind it. ⇒ Ein Zeiger, der zur Laufzeit übergeben wird; der Quelltext kann nicht sagen, welche Komponente dahinter steht.
Whatever is in the file it loads ({p}) when it runs; the source can't say what that is. ⇒ Was immer zur Laufzeit in der Datei steht, die es lädt ({p}); der Quelltext kann nicht sagen, was das ist.
The author, written so the source doesn't show it plainly. ⇒ Der Autor, so geschrieben, dass der Quelltext es nicht offen zeigt.
The author, written so the source doesn't show it plainly ({h}). ⇒ Der Autor, so geschrieben, dass der Quelltext es nicht offen zeigt ({h}).
The author, written so the source doesn't show it plainly. The scan worked it out: {x}. ⇒ Der Autor, so geschrieben, dass der Quelltext es nicht offen zeigt. Der Scan hat es ermittelt: {x}.
The author, written so the source doesn't show it plainly ({h}). The scan worked it out: {x}. ⇒ Der Autor, so geschrieben, dass der Quelltext es nicht offen zeigt ({h}). Der Scan hat es ermittelt: {x}.
# ---- reasons
The value is {h}. ⇒ Der Wert ist {h}.
Hidden on purpose ({h}); worked out from the source: {x} ⇒ Absichtlich verborgen ({h}); aus dem Quelltext ermittelt: {x}
Ends at {u}. ⇒ Endet bei: {u}.
Ends at {n} more values set at run time. ⇒ Endet bei {n} weiteren zur Laufzeit gesetzten Werten.
Stopped {n} steps deep at {x} ⇒ In {n} Schritten Tiefe angehalten bei {x}
Stopped after {n} steps in all at {x} ⇒ Nach insgesamt {n} Schritten angehalten bei {x}
Stopped {n} steps deep at {x}. The place is found; the rest of the name lies further on. ⇒ In {n} Schritten Tiefe angehalten bei {x}. Der Ort ist gefunden; der Rest des Namens liegt weiter hinten.
Stopped after {n} steps in all at {x}. The place is found; the rest of the name lies further on. ⇒ Nach insgesamt {n} Schritten angehalten bei {x}. Der Ort ist gefunden; der Rest des Namens liegt weiter hinten.
The source doesn't show where this comes from. ⇒ Der Quelltext zeigt nicht, woher das kommt.
Comes from what the user picks in a list in the window: {x}. ⇒ Quelle: die Auswahl des Benutzers in einer Liste im Fenster: {x}.
Comes from what the user picks in a list in the window: {x}; the list offers what's found in a folder while the app runs ({x2}). ⇒ Quelle: die Auswahl des Benutzers in einer Liste im Fenster: {x}; die Liste bietet an, was zur Laufzeit in einem Ordner gefunden wird ({x2}).
Comes from what the user picks in a list in the window: {x}; the list offers values written in the source ({x2}). ⇒ Quelle: die Auswahl des Benutzers in einer Liste im Fenster: {x}; die Liste bietet Werte aus dem Quelltext an ({x2}).
Comes from {p}. ⇒ Quelle: {p}.
Depends on {u}. ⇒ Abhängig von: {u}.
Depends on {n} more values set at run time. ⇒ Abhängig von {n} weiteren zur Laufzeit gesetzten Werten.
Followed over {n} steps in {n2} file. ⇒ Über {n} Schritte in {n2} Datei verfolgt.
Followed over {n} steps in {n2} files. ⇒ Über {n} Schritte in {n2} Dateien verfolgt.
{n} calls: {k}. ⇒ {n} Aufrufe: {k}.
{n} calls: {k}; {n2} more comes from code only tests call. ⇒ {n} Aufrufe: {k}; {n2} weiterer stammt aus Code, den nur Tests aufrufen.
{n} calls: {k}; {n2} more come from code only tests call. ⇒ {n} Aufrufe: {k}; {n2} weitere stammen aus Code, den nur Tests aufrufen.
{n} calls: {k}; {n2} more not followed. ⇒ {n} Aufrufe: {k}; {n2} weitere nicht verfolgt.
{n} calls: {k}; {n2} more comes from code only tests call; {n3} more not followed. ⇒ {n} Aufrufe: {k}; {n2} weiterer stammt aus Code, den nur Tests aufrufen; {n3} weitere nicht verfolgt.
{n} calls: {k}; {n2} more come from code only tests call; {n3} more not followed. ⇒ {n} Aufrufe: {k}; {n2} weitere stammen aus Code, den nur Tests aufrufen; {n3} weitere nicht verfolgt.
At {x}: {s} ⇒ In {x} – {s}
The program is fixed ({x}); one argument is decided while it runs: {x2}. ⇒ Das Programm steht fest ({x}); ein Argument wird zur Laufzeit bestimmt: {x2}.
The program is fixed ({x}); {n} arguments are decided while it runs: {x2}. ⇒ Das Programm steht fest ({x}); {n} Argumente werden zur Laufzeit bestimmt: {x2}.
Which program it starts isn't in the source. ⇒ Welches Programm es startet, steht nicht im Quelltext.
What it's given isn't in the source. ⇒ Was es übergeben bekommt, steht nicht im Quelltext.
What the data is can't be read without decoding it; check what the code does with it. ⇒ Was die Daten sind, lässt sich ohne Dekodieren nicht lesen; prüfen Sie, was der Code damit tut.
Binary data in the source can hide code or text; check what the code does with it. ⇒ Binärdaten im Quelltext können Code oder Text verbergen; prüfen Sie, was der Code damit tut.
It runs text as PowerShell code (Invoke-Expression), so what finally runs isn't in the source. ⇒ Es führt Text als PowerShell-Code aus (Invoke-Expression); was am Ende läuft, steht also nicht im Quelltext.
Loads code from bytes or a name computed at run time: what runs isn't in this source. ⇒ Lädt Code aus Bytes oder über einen zur Laufzeit berechneten Namen: Was läuft, steht nicht in diesem Quelltext.
The code it loads lives outside this source. ⇒ Der geladene Code liegt außerhalb dieses Quelltexts.
Runs text as PowerShell code. ⇒ Führt Text als PowerShell-Code aus.
Runs a shell command assembled at run time. ⇒ Führt einen zur Laufzeit zusammengesetzten Shell-Befehl aus.
The PowerShell it runs is assembled at run time. ⇒ Das PowerShell, das es ausführt, wird zur Laufzeit zusammengesetzt.
The name is picked while it runs, one of {n} written in the source, but it can only reach {x}, made in this method, and the {n2} types its properties declare, all the app's own. ⇒ Der Name wird zur Laufzeit gewählt, einer von {n} im Quelltext, aber er kann nur {x} erreichen, in dieser Methode erzeugt, und die {n2} Typen, die dessen Eigenschaften deklarieren, alle aus der App selbst.
The name is picked while it runs, one of {n} written in the source, but it can only reach {x}, made in this method, and the {n2} type its properties declare, all the app's own. ⇒ Der Name wird zur Laufzeit gewählt, einer von {n} im Quelltext, aber er kann nur {x} erreichen, in dieser Methode erzeugt, und den {n2} Typ, den dessen Eigenschaften deklarieren, alle aus der App selbst.
The name is picked while it runs, but it can only reach {x}, made in this method, and the {n2} types its properties declare, all the app's own. ⇒ Der Name wird zur Laufzeit gewählt, aber er kann nur {x} erreichen, in dieser Methode erzeugt, und die {n2} Typen, die dessen Eigenschaften deklarieren, alle aus der App selbst.
The type it creates is decided at run time, so what runs can't be read in the source. ⇒ Welchen Typ es erzeugt, entscheidet sich zur Laufzeit; was läuft, lässt sich also nicht im Quelltext lesen.
The name it looks up is computed at run time, so what runs can't be read in the source. ⇒ Der Name, den es nachschlägt, wird zur Laufzeit berechnet; was läuft, lässt sich also nicht im Quelltext lesen.
The library's name is computed, so which native code runs isn't in the source. ⇒ Der Name der Bibliothek wird berechnet; welcher native Code läuft, steht also nicht im Quelltext.
Which code runs depends on a pointer known only at run time. ⇒ Welcher Code läuft, hängt von einem Zeiger ab, der erst zur Laufzeit bekannt ist.
The code that runs is built while the app runs; it isn't in the source. ⇒ Der Code, der läuft, entsteht zur Laufzeit; er steht nicht im Quelltext.
The code that runs is built from an expression tree while the app runs; read how the tree is put together. ⇒ Der Code, der läuft, entsteht zur Laufzeit aus einem Ausdrucksbaum; lesen Sie, wie der Baum zusammengesetzt wird.
The code that runs is compiled while the app runs; follow where its text comes from. ⇒ Der Code, der läuft, wird zur Laufzeit kompiliert; verfolgen Sie, woher sein Text kommt.
Which program it drives depends on a name computed at run time. ⇒ Welches Programm es steuert, hängt von einem zur Laufzeit berechneten Namen ab.
Which component is behind the pointer is known only at run time. ⇒ Welche Komponente hinter dem Zeiger steht, ist erst zur Laufzeit bekannt.
Which component is behind the pointer, and which interface it's asked for, is known only at run time. ⇒ Welche Komponente hinter dem Zeiger steht und nach welcher Schnittstelle gefragt wird, ist erst zur Laufzeit bekannt.
The connection string isn't in the source. ⇒ Die Verbindungszeichenfolge steht nicht im Quelltext.
The script's commands aren't in the source the scan followed. ⇒ Die Befehle des Skripts stehen nicht in dem Quelltext, dem der Scan gefolgt ist.
The commands are in the source; parts of the script (names, values) are filled in while it runs. ⇒ Die Befehle stehen im Quelltext; Teile des Skripts (Namen, Werte) werden zur Laufzeit eingesetzt.
The source doesn't show which folder it watches. ⇒ Der Quelltext zeigt nicht, welchen Ordner es überwacht.
Decided outside this repo: pinned to a tag or branch, not a commit, so whoever controls that tag or branch decides what runs. ⇒ Außerhalb dieses Repos entschieden: an ein Tag oder einen Branch gebunden, nicht an einen Commit; wer dieses Tag oder diesen Branch kontrolliert, entscheidet also, was läuft.
Decided outside this repo: pinned to a tag or branch, not a commit, so whoever controls {x} decides what runs. ⇒ Außerhalb dieses Repos entschieden: an ein Tag oder einen Branch gebunden, nicht an einen Commit; wer {x} kontrolliert, entscheidet also, was läuft.
The host is fixed: {x} throws for any other. The rest of the address is decided while it runs. ⇒ Der Host steht fest: {x} wirft für jeden anderen eine Ausnahme. Der Rest der Adresse wird zur Laufzeit bestimmt.
# ---- notes
{x} passes the value straight on; it's decided at the one call listed. ⇒ {x} reicht den Wert unverändert weiter; entschieden wird er an dem einen aufgeführten Aufruf.
{x} passes the value straight on; it's decided at the calls listed. ⇒ {x} reicht den Wert unverändert weiter; entschieden wird er an den aufgeführten Aufrufen.
{x} adds to the value and passes it on; where it starts is decided at the one call listed. ⇒ {x} ergänzt den Wert und reicht ihn weiter; wo er beginnt, entscheidet sich an dem einen aufgeführten Aufruf.
{x} adds to the value and passes it on; where it starts is decided at the calls listed. ⇒ {x} ergänzt den Wert und reicht ihn weiter; wo er beginnt, entscheidet sich an den aufgeführten Aufrufen.
The helpers {l} pass the value straight on; it's decided at the one call listed. ⇒ Die Hilfsmethoden {l} reichen den Wert unverändert weiter; entschieden wird er an dem einen aufgeführten Aufruf.
The helpers {l} pass the value straight on; it's decided at the calls listed. ⇒ Die Hilfsmethoden {l} reichen den Wert unverändert weiter; entschieden wird er an den aufgeführten Aufrufen.
The helpers {l} pass the value on, adding to it on the way; where it starts is decided at the one call listed. ⇒ Die Hilfsmethoden {l} reichen den Wert weiter und ergänzen ihn dabei; wo er beginnt, entscheidet sich an dem einen aufgeführten Aufruf.
The helpers {l} pass the value on, adding to it on the way; where it starts is decided at the calls listed. ⇒ Die Hilfsmethoden {l} reichen den Wert weiter und ergänzen ihn dabei; wo er beginnt, entscheidet sich an den aufgeführten Aufrufen.
A relative path: it lands in the working folder, which is the exe's folder when started by double-click and the shell's folder when started from one. ⇒ Ein relativer Pfad: Er landet im Arbeitsordner; das ist der Ordner der exe beim Start per Doppelklick und der Ordner der Shell beim Start aus einer Shell.
Where it is isn't fixed in the source; it can reach whatever the user can. ⇒ Wo es liegt, legt der Quelltext nicht fest; es kann alles erreichen, was der Benutzer erreichen kann.
Where it is isn't fixed in the source; it can reach whatever the administrator can. ⇒ Wo es liegt, legt der Quelltext nicht fest; es kann alles erreichen, was der Administrator erreichen kann.
Starts in its own folder, but a setting ({x}) names the rest; set to a full path, it can point anywhere the user can reach. ⇒ Beginnt im eigenen Ordner, aber eine Einstellung ({x}) bestimmt den Rest; ist sie ein vollständiger Pfad, kann es überallhin zeigen, wo der Benutzer hinkommt.
Starts in its own folder, but a setting ({x}) names the rest; set to a full path, it can point anywhere the administrator can reach. ⇒ Beginnt im eigenen Ordner, aber eine Einstellung ({x}) bestimmt den Rest; ist sie ein vollständiger Pfad, kann es überallhin zeigen, wo der Administrator hinkommt.
Starts in its own folder as far as the scan followed it; it stopped before it reached all that decides the rest, which can point anywhere the user can reach. ⇒ Beginnt im eigenen Ordner, soweit der Scan es verfolgt hat; er hielt an, bevor er alles erreichte, was den Rest bestimmt, und der kann überallhin zeigen, wo der Benutzer hinkommt.
Starts in its own folder as far as the scan followed it; it stopped before it reached all that decides the rest, which can point anywhere the administrator can reach. ⇒ Beginnt im eigenen Ordner, soweit der Scan es verfolgt hat; er hielt an, bevor er alles erreichte, was den Rest bestimmt, und der kann überallhin zeigen, wo der Administrator hinkommt.
Starts with Windows. ⇒ Startet mit Windows.
Subfolders are included. ⇒ Unterordner sind eingeschlossen.
It reads the names of what changes there, not the contents, for as long as the watcher lives. ⇒ Es liest die Namen dessen, was sich dort ändert, nicht die Inhalte, solange der Watcher besteht.
Tests call {x} with: {p} (a test's value; the app itself doesn't call it). ⇒ Tests rufen {x} auf mit: {p} (ein Wert aus einem Test; die App selbst ruft es nicht auf).
The code checks it's an http or https address before it opens it ({x}). ⇒ Der Code prüft, dass es eine http- oder https-Adresse ist, bevor er sie öffnet ({x}).
The code checks it's an http or https address before it opens it ({x}, through {x2}). ⇒ Der Code prüft, dass es eine http- oder https-Adresse ist, bevor er sie öffnet ({x}, über {x2}).
Through {x} ({x2}), which starts the program with this call's arguments. ⇒ Über {x} ({x2}), das das Programm mit den Argumenten dieses Aufrufs startet.
Through {x} ({x2}), which adds to its parameter {x3} and passes that to {x4}. ⇒ Über {x} ({x2}), das seinen Parameter {x3} ergänzt und an {x4} weitergibt.
Through {x} ({x2}), which passes its parameter {x3} to {x4}. ⇒ Über {x} ({x2}), das seinen Parameter {x3} an {x4} weitergibt.
Whoever can edit the settings ({x}) decides which page it opens. ⇒ Wer die Einstellungen ({x}) bearbeiten kann, entscheidet, welche Seite es öffnet.
Whoever can edit the settings ({x}) decides what it opens. ⇒ Wer die Einstellungen ({x}) bearbeiten kann, entscheidet, was es öffnet.
Window appearance only. ⇒ Nur das Erscheinungsbild des Fensters.
Windows answers this from the computer itself, as a rule. ⇒ Das beantwortet Windows in der Regel vom Computer selbst aus.
Windows opens it by what it is: a web address in the browser, a file with its program, but a program, a script or another kind of link (ms-settings:, file:) would run or open that instead. The code doesn't check which it is. ⇒ Windows öffnet es nach dem, was es ist: eine Webadresse im Browser, eine Datei mit ihrem Programm; ein Programm, ein Skript oder eine andere Art von Link (ms-settings:, file:) würde dagegen ausgeführt oder geöffnet. Der Code prüft nicht, was davon es ist.
Among the values the scan found: {x}; the source doesn't show it's always a web address. ⇒ Unter den Werten, die der Scan fand: {x}; der Quelltext zeigt nicht, dass es immer eine Webadresse ist.
Anyone with the source has it. Rotate it, and keep it outside the code. ⇒ Wer den Quelltext hat, hat es. Ersetzen Sie es und halten Sie es außerhalb des Codes.
Third-party code runs in the CI job, with its token and secrets. ⇒ Code Dritter läuft im CI-Job, mit dessen Token und Secrets.
Runs on every machine that builds the repo, with that user's rights. ⇒ Läuft auf jedem Rechner, der das Repo baut, mit den Rechten des jeweiligen Benutzers.
Scheduled tasks can start programs later and as other accounts. ⇒ Geplante Aufgaben können Programme später und unter anderen Konten starten.
A shortcut names a program and its arguments: what runs when it's opened. ⇒ Eine Verknüpfung nennt ein Programm und seine Argumente: das, was beim Öffnen läuft.
Copies, moves and deletes files the way Explorer does, recycle bin and elevation prompt included. ⇒ Kopiert, verschiebt und löscht Dateien so, wie der Explorer es tut, einschließlich Papierkorb und Abfrage nach erhöhten Rechten.
A Run key: starts a program with Windows. ⇒ Ein Autostart-Eintrag in der Registry (Run-Schlüssel): startet ein Programm mit Windows.
A policy key: changes how Windows or an app behaves. ⇒ Ein Richtlinienschlüssel: ändert, wie sich Windows oder eine App verhält.
Under Classes: file types, protocols or COM registrations. ⇒ Unter Classes: Dateitypen, Protokolle oder COM-Registrierungen.
The SAM hive: it holds the local accounts' password hashes. ⇒ Die SAM-Struktur: Sie enthält die Kennwort-Hashes der lokalen Konten.
The SECURITY hive: it holds the system's stored secrets (LSA secrets, cached logons). ⇒ Die SECURITY-Struktur: Sie enthält die gespeicherten Geheimnisse des Systems (LSA-Secrets, zwischengespeicherte Anmeldungen).
A restart: the program it starts is this app's own exe, found while it runs (Environment.ProcessPath and the like). ⇒ Ein Neustart: Das gestartete Programm ist die eigene exe dieser App, zur Laufzeit ermittelt (Environment.ProcessPath und Ähnliches).
Everything this app runs or loads runs as administrator; files and keys it writes keep the scope of where they are. ⇒ Alles, was diese App ausführt oder lädt, läuft als Administrator; Dateien und Schlüssel, die sie schreibt, behalten die Reichweite ihres Ortes.
Whenever the user is an administrator, everything this app runs or loads runs as one; files and keys it writes keep the scope of where they are. ⇒ Immer wenn der Benutzer Administrator ist, läuft alles, was diese App ausführt oder lädt, als Administrator; Dateien und Schlüssel, die sie schreibt, behalten die Reichweite ihres Ortes.
In CI this runs with {x} in its environment ({x2}). ⇒ In CI läuft das mit {x} in seiner Umgebung ({x2}).
Sends: {i}. ⇒ Sendet: {i}.
Called: {x}. ⇒ Aufgerufen: {x}.
{n} unsafe blocks in this method (lines {x}). ⇒ {n} unsafe-Blöcke in dieser Methode (Zeilen {x}).
Calls native code through a function pointer (delegate* unmanaged): the way into native code without a [DllImport]. ⇒ Ruft nativen Code über einen Funktionszeiger auf (delegate* unmanaged): der Weg in nativen Code ohne [DllImport].
A function pointer runs whatever address it holds; where that address comes from is for the reader to check. ⇒ Ein Funktionszeiger führt aus, was an der Adresse liegt, die er enthält; woher diese Adresse kommt, muss der Leser prüfen.
{x}: {u} (line {n}). ⇒ {x}: {u} (Zeile {n}).
{x}: {u} (lines {x2}). ⇒ {x}: {u} (Zeilen {x2}).
{x}: {u}. ⇒ {x}: {u}.
A GUID doesn't say which program it is; look it up in the registry (HKEY_CLASSES_ROOT\Interface or \CLSID). ⇒ Eine GUID sagt nicht, welches Programm es ist; schlagen Sie sie in der Registry nach (HKEY_CLASSES_ROOT\Interface oder \CLSID).
A class ID doesn't say which program it is; look it up in the registry. ⇒ Eine Klassen-ID sagt nicht, welches Programm es ist; schlagen Sie sie in der Registry nach.
The declaration doesn't spell its GUID out here, so the source doesn't say which component it is. ⇒ Die Deklaration schreibt ihre GUID hier nicht aus; der Quelltext sagt also nicht, welche Komponente es ist.
What it runs is set by the AddScript or AddCommand calls; each is listed on its own. ⇒ Was es ausführt, legen die Aufrufe von AddScript oder AddCommand fest; jeder ist einzeln aufgeführt.
Can run commands and change the registry. ⇒ Kann Befehle ausführen und die Registry ändern.
Listens on every network interface, so other machines can connect. ⇒ Lauscht auf jeder Netzwerkschnittstelle, sodass sich andere Rechner verbinden können.
A prefix other than localhost needs a URL reservation, usually made as administrator. ⇒ Ein anderes Präfix als localhost braucht eine URL-Reservierung, die meist als Administrator angelegt wird.
Logs in with the current user's Windows account. ⇒ Meldet sich mit dem Windows-Konto des aktuellen Benutzers an.
Logs in with a database user name and password. ⇒ Meldet sich mit einem Datenbank-Benutzernamen und Kennwort an.
A relative address, joined to the client's BaseAddress. ⇒ Eine relative Adresse, die an die BaseAddress des Clients angehängt wird.
If this address is relative, the client joins it to its BaseAddress ({x}); the source doesn't show which it is. ⇒ Ist diese Adresse relativ, hängt der Client sie an seine BaseAddress ({x}) an; der Quelltext zeigt nicht, was zutrifft.
Saves to {p}. ⇒ Speichert nach: {p}.
Run by {x} ({x2}), which starts PowerShell. ⇒ Ausgeführt von {x} ({x2}), das PowerShell startet.
Only an administrator holds these; turning them on lets this process go past the usual permissions. ⇒ Nur ein Administrator besitzt diese; sie einzuschalten lässt diesen Prozess die üblichen Berechtigungen übergehen.
With this import the calls are written without the class name (As(…), Add(…)), which the scan can't tell from the repo's own methods: read this file for them. ⇒ Mit diesem Import stehen die Aufrufe ohne den Klassennamen da (As(…), Add(…)); der Scan kann sie nicht von den eigenen Methoden des Repos unterscheiden: Lesen Sie diese Datei dafür.
Uses build properties set elsewhere. ⇒ Verwendet Build-Eigenschaften, die anderswo gesetzt werden.
The inline task's code is not scanned; read it in the build file. ⇒ Der Code der Inline-Aufgabe wird nicht gescannt; lesen Sie ihn in der Build-Datei.
What it imports isn't in the zip. ⇒ Was es importiert, ist nicht im Zip.
A script file, not C#: the scan names what it runs but doesn't follow it. Whether the app starts it shows in its process findings. ⇒ Eine Skriptdatei, kein C#: Der Scan nennt, was sie ausführt, folgt ihr aber nicht. Ob die App sie startet, zeigen ihre Prozess-Befunde.
{x}: too complex to follow in time; read it yourself. ⇒ {x}: zu komplex, um es in der Zeit zu verfolgen; lesen Sie es selbst.
# ---- looks inside
Any type it's given by name, including Windows' and .NET's own (such as Process or Registry). ⇒ Jeder Typ, der ihm über den Namen genannt wird, auch die von Windows und .NET selbst (etwa Process oder Registry).
Only the app's own types ({x}) and what they contain. ⇒ Nur die eigenen Typen der App ({x}) und was sie enthalten.
Only the app's own types ({x}) and what they contain; it can only create types those declare. ⇒ Nur die eigenen Typen der App ({x}) und was sie enthalten; es kann nur Typen erzeugen, die diese deklarieren.
{x} changes machine settings; most of what it does needs administrator rights. ⇒ {x} ändert Einstellungen des Computers; das meiste, was es tut, braucht Administratorrechte.
[CoClass(typeof({x}))]: "new {x2}()" creates the COM object {x3}. ⇒ [CoClass(typeof({x}))]: „new {x2}()“ erzeugt das COM-Objekt {x3}.
# ---- what the scan didn't cover
{n} {x} file (not C#; not scanned): {x2} ⇒ {n} {x}-Datei (kein C#; nicht gescannt): {x2}
{n} {x} files (not C#; not scanned): {x2} ⇒ {n} {x}-Dateien (kein C#; nicht gescannt): {x2}
{x} ({n} MB): too large to read. ⇒ {x} ({n} MB): zu groß zum Lesen.
{x}: left out of its project's build (Compile Remove), so not scanned. ⇒ {x}: aus dem Build ihres Projekts ausgenommen (Compile Remove), daher nicht gescannt.
Inline build tasks: the C# inside build files is listed, not followed. ⇒ Inline-Build-Aufgaben: Das C# in Build-Dateien wird aufgeführt, aber nicht verfolgt.
NuGet packages: their code isn't in the zip. A package can also run its own build steps and analyzers. ⇒ NuGet-Pakete: Ihr Code ist nicht im Zip. Ein Paket kann außerdem eigene Build-Schritte und Analyzer ausführen.
Referenced DLL files: compiled code, not readable here. ⇒ Referenzierte DLL-Dateien: kompilierter Code, hier nicht lesbar.
""";

    private const string ClauseTable = """
# what a value depends on, or where a trace ends
{x}, a setting in {x2}, filled from JSON at {x3} ⇒ {x}, eine Einstellung in {x2}, gefüllt aus JSON in {x3}
{x}, a property set at run time (several types have a {x2}; the source doesn't say which this is) ⇒ {x}, eine zur Laufzeit gesetzte Eigenschaft (mehrere Typen haben eine Eigenschaft {x2}; der Quelltext sagt nicht, welche gemeint ist)
{x}, a property or field set at run time (by binding, deserialising or a setter elsewhere) ⇒ {x}, eine Eigenschaft oder ein Feld, zur Laufzeit gesetzt (durch Bindung, Deserialisierung oder einen Setter an anderer Stelle)
{x}, a property or field set at run time (it starts empty) ⇒ {x}, eine Eigenschaft oder ein Feld, zur Laufzeit gesetzt (anfangs leer)
{x}, a property or field set at run time ⇒ {x}, eine Eigenschaft oder ein Feld, zur Laufzeit gesetzt
{x}, set by an out argument ⇒ {x}, durch ein out-Argument gesetzt
{x}, which the scan can't place ⇒ {x}, das der Scan nicht einordnen kann
{x}, filled in {n} places; the first {n2} are followed ⇒ {x}, an {n} Stellen gefüllt; den ersten {n2} wird gefolgt
{x}, one of {n} values set where a {x2} is made; the first {n2} are followed ⇒ {x}, einer von {n} Werten, gesetzt, wo ein {x2} erzeugt wird; den ersten {n2} wird gefolgt
{x}, set where a {x2} is made; the scan didn't find where that is ⇒ {x}, gesetzt, wo ein {x2} erzeugt wird; der Scan hat nicht gefunden, wo das ist
{x}, which the compiler fills in with the calling method's name ⇒ {x}, vom Compiler mit dem Namen der aufrufenden Methode gefüllt
{x}, which the compiler fills in with the calling line's number ⇒ {x}, vom Compiler mit der Nummer der aufrufenden Zeile gefüllt
{x}, which the compiler fills in with the text of an argument as it's written at the call ⇒ {x}, vom Compiler mit dem Text eines Arguments gefüllt, wie er am Aufruf steht
parameter {x} of {x2}, which nothing in the C# calls; {x3} names it, so XAML wires it up ⇒ Parameter {x} von {x2}, das nichts im C#-Code aufruft; {x3} nennt es, also verdrahtet XAML es
parameter {x} of {x2}, which nothing in the C# calls; it's passed on as a delegate at {x3} ⇒ Parameter {x} von {x2}, das nichts im C#-Code aufruft; es wird in {x3} als Delegat weitergegeben
parameter {x} of {x2}, which nothing in the app calls; only tests use it ({x3}) ⇒ Parameter {x} von {x2}, das nichts in der App aufruft; nur Tests verwenden es ({x3})
parameter {x} of {x2}, which nothing in the repo calls (an interface, reflection, a framework, or code outside the repo) ⇒ Parameter {x} von {x2}, das nichts im Repo aufruft (eine Schnittstelle, Reflection, ein Framework oder Code außerhalb des Repos)
lambda parameter {x} ({x2}), set by whoever calls the lambda ⇒ Lambda-Parameter {x} ({x2}), gesetzt von dem, der das Lambda aufruft
# what a call outside C#'s checks does
treats an object or a reference as another type, with no check that it is one ⇒ behandelt ein Objekt oder eine Referenz als anderen Typ, ohne zu prüfen, ob es einer ist
turns a pointer or a read-only reference into a writable reference ⇒ macht aus einem Zeiger oder einer schreibgeschützten Referenz eine schreibbare Referenz
hands out a writable reference into a boxed value ⇒ gibt eine schreibbare Referenz in einen geboxten Wert heraus
reads a value's bits as another type ⇒ liest die Bits eines Werts als anderen Typ
reads a value of any type from an address ⇒ liest einen Wert beliebigen Typs von einer Adresse
writes a value of any type to an address ⇒ schreibt einen Wert beliebigen Typs an eine Adresse
moves a reference by a count, past the end of the object if the count says so ⇒ verschiebt eine Referenz um eine Anzahl, auch über das Ende des Objekts hinaus, wenn die Anzahl es vorgibt
moves a reference back by a count, before the start of the object if the count says so ⇒ verschiebt eine Referenz um eine Anzahl zurück, auch vor den Anfang des Objekts, wenn die Anzahl es vorgibt
moves a reference by a number of bytes, with no bounds ⇒ verschiebt eine Referenz um eine Anzahl Bytes, ohne Grenzen
moves a reference back by a number of bytes, with no bounds ⇒ verschiebt eine Referenz um eine Anzahl Bytes zurück, ohne Grenzen
copies a value to or from an address ⇒ kopiert einen Wert an eine oder von einer Adresse
copies a number of bytes between two addresses, with no bounds ⇒ kopiert eine Anzahl Bytes zwischen zwei Adressen, ohne Grenzen
fills a number of bytes from an address on, with no bounds ⇒ füllt eine Anzahl Bytes ab einer Adresse, ohne Grenzen
turns a reference into a raw pointer the garbage collector doesn't follow ⇒ macht aus einer Referenz einen rohen Zeiger, dem der Garbage Collector nicht folgt
makes a reference to nothing; reading or writing through it crashes ⇒ erzeugt eine Referenz auf nichts; Lesen oder Schreiben darüber führt zum Absturz
leaves a variable uninitialised ⇒ lässt eine Variable uninitialisiert
builds a span of any length from one reference ⇒ baut aus einer Referenz einen Span beliebiger Länge
hands out a reference to a span's first element, without its length ⇒ gibt eine Referenz auf das erste Element eines Spans heraus, ohne dessen Länge
hands out a reference to an array's first element, without its length ⇒ gibt eine Referenz auf das erste Element eines Arrays heraus, ohne dessen Länge
reads a span of one struct type as another; the length is still checked, layout and type are not ⇒ liest einen Span eines Struct-Typs als einen anderen; die Länge wird weiter geprüft, Layout und Typ nicht
reads structs as raw bytes; the length is still checked, layout and type are not ⇒ liest Structs als rohe Bytes; die Länge wird weiter geprüft, Layout und Typ nicht
reads bytes as a struct, in place; the length is still checked, layout and type are not ⇒ liest Bytes an Ort und Stelle als Struct; die Länge wird weiter geprüft, Layout und Typ nicht
reads a struct from raw bytes; the length is still checked, layout and type are not ⇒ liest ein Struct aus rohen Bytes; die Länge wird weiter geprüft, Layout und Typ nicht
writes a struct as raw bytes; the length is still checked, layout and type are not ⇒ schreibt ein Struct als rohe Bytes; die Länge wird weiter geprüft, Layout und Typ nicht
hands out a list's internal array; the span goes stale when the list changes ⇒ gibt das interne Array einer Liste heraus; der Span veraltet, wenn sich die Liste ändert
hands out a reference into a dictionary's internal storage ⇒ gibt eine Referenz in den internen Speicher eines Dictionary heraus
hands out a reference into a dictionary's internal storage, or a reference to nothing ⇒ gibt eine Referenz in den internen Speicher eines Dictionary heraus, oder eine Referenz auf nichts
sets a list's count without clearing it, so old or uninitialised elements can show ⇒ setzt die Anzahl einer Liste, ohne sie zu leeren; alte oder uninitialisierte Elemente können so sichtbar werden
reads text from a raw address, up to the first zero it meets ⇒ liest Text von einer rohen Adresse, bis zur ersten Null
reads text from a raw address, as long as the length stored in front of it says ⇒ liest Text von einer rohen Adresse, so lang, wie die davor gespeicherte Länge angibt
reads a struct from a raw address ⇒ liest ein Struct von einer rohen Adresse
writes a struct to a raw address ⇒ schreibt ein Struct an eine rohe Adresse
copies between an array and a raw address, with no bounds on the address's side ⇒ kopiert zwischen einem Array und einer rohen Adresse, ohne Grenzen auf der Seite der Adresse
reads a value from a raw address ⇒ liest einen Wert von einer rohen Adresse
writes a value to a raw address ⇒ schreibt einen Wert an eine rohe Adresse
turns an array element into a raw address ⇒ macht aus einem Array-Element eine rohe Adresse
makes an array whose contents weren't cleared ⇒ erzeugt ein Array, dessen Inhalt nicht gelöscht wurde
# what a native function can do
can observe keyboard or mouse input system-wide ⇒ kann Tastatur- oder Mauseingaben systemweit beobachten
can read the keyboard state ⇒ kann den Zustand der Tastatur lesen
can type and click as if the user did ⇒ kann tippen und klicken, als täte es der Benutzer
can type as if the user did ⇒ kann tippen, als täte es der Benutzer
can click as if the user did ⇒ kann klicken, als täte es der Benutzer
writes into another process ⇒ schreibt in einen anderen Prozess
reads another process's memory ⇒ liest den Speicher eines anderen Prozesses
runs code inside another process ⇒ führt Code in einem anderen Prozess aus
allocates memory in another process ⇒ reserviert Speicher in einem anderen Prozess
can dump another process's memory ⇒ kann den Speicher eines anderen Prozesses auslesen (Dump)
can block the user's keyboard and mouse ⇒ kann Tastatur und Maus des Benutzers sperren
downloads files from the internet ⇒ lädt Dateien aus dem Internet herunter
mounts a hive file under HKLM or HKU, for everyone on the computer, until it's unloaded ⇒ bindet eine Registry-Strukturdatei unter HKLM oder HKU ein, für alle auf dem Computer, bis sie entladen wird
opens a hive file privately, for this process only ⇒ öffnet eine Registry-Strukturdatei privat, nur für diesen Prozess
saves a registry key and everything under it to a file ⇒ speichert einen Registry-Schlüssel und alles darunter in eine Datei
overwrites a registry key with the contents of a file ⇒ überschreibt einen Registry-Schlüssel mit dem Inhalt einer Datei
replaces a registry hive file at the next start ⇒ ersetzt eine Registry-Strukturdatei beim nächsten Start
turns privileges of the process on or off ⇒ schaltet Privilegien des Prozesses ein oder aus
extracts files from a Windows image (.wim) ⇒ extrahiert Dateien aus einem Windows-Image (.wim)
applies a whole Windows image (.wim) to a folder or drive ⇒ wendet ein ganzes Windows-Image (.wim) auf einen Ordner oder ein Laufwerk an
mounts a Windows image (.wim) into a folder ⇒ bindet ein Windows-Image (.wim) in einen Ordner ein
""";
}
