using System.Text.RegularExpressions;

namespace RepoLegibility.Core;

/// <summary>
/// The report's words in German. The scan writes its findings once, in English; this says the same in German where
/// a German report is asked for. Nothing here decides anything: keys, numbers, scopes and grades are the scan's.
/// What has no German form yet is left as the scan wrote it, whole, never half of a sentence.
/// File names, paths, code and the names of calls stay as they are in the source.
/// </summary>
public static partial class German
{
    // ---- names ---------------------------------------------------------------------------------------

    public static string Of(Scope scope) => scope switch
    {
        Scope.App => "App-Bereich",
        Scope.User => "Benutzer-Bereich",
        Scope.Admin => "Admin-Bereich",
        _ => "Webdienst-Bereich"
    };

    public static string Short(Scope scope) => scope switch
    {
        Scope.App => "App",
        Scope.User => "Benutzer",
        Scope.Admin => "Admin",
        _ => "Webdienst"
    };

    public static string Of(Legibility legibility) => legibility switch
    {
        Legibility.Clear => "Klar",
        Legibility.PartlyClear => "Laufzeit",
        Legibility.Untraced => "Nicht verfolgt",
        Legibility.Obscured => "Verschleiert",
        _ => "Undurchsichtig"
    };

    public static string Explain(Legibility legibility) => legibility switch
    {
        Legibility.Clear => "Der Quelltext zeigt, was geschieht und wo.",
        Legibility.PartlyClear => "Der Quelltext zeigt, was geschieht; wo genau, entscheidet sich erst, während die App läuft.",
        Legibility.Untraced => "Der Scan konnte nicht verfolgen, woher das kommt; ein Mensch kann es.",
        Legibility.Obscured => "Der Quelltext enthält es, aber so geschrieben, dass es sich nicht lesen lässt: kodiert oder aus Teilen zusammengesetzt. "
                               + "Diese Teile sollte man zuerst ansehen – es ist in den meisten Fällen ungewöhnlich und durch die dabei entstehende Intransparenz riskant, wenn der Code so etwas enthält.",
        _ => "Der Quelltext kann nicht zeigen, was hier geschieht: Es hängt von etwas ab, das erst feststeht, während die App läuft."
    };

    public static string Of(Origin origin) => origin switch
    {
        Origin.App => "App-Code",
        Origin.Tests => "Tests",
        Origin.Build => "Build",
        _ => "CI"
    };

    public static string Of(FindingKind kind) => kind switch
    {
        FindingKind.FileWrite => "Datei schreiben",
        FindingKind.FileDelete => "Datei löschen",
        FindingKind.FileRead => "Datei lesen",
        FindingKind.FolderListing => "Ordner auflisten",
        FindingKind.RegistryWrite => "Registry schreiben",
        FindingKind.RegistryRead => "Registry lesen",
        FindingKind.Network => "Netzwerk",
        FindingKind.Listens => "Wartet auf Verbindungen",
        FindingKind.Database => "Datenbank",
        FindingKind.Process => "Startet einen Prozess",
        FindingKind.Elevation => "Rechteerhöhung",
        FindingKind.Identity => "Identität",
        FindingKind.Credential => "Anmeldedaten",
        FindingKind.Secret => "Geheimnis im Code",
        FindingKind.Reflection => "Reflection",
        FindingKind.LoadsCode => "Lädt Code",
        FindingKind.NativeCode => "Nativer Code",
        FindingKind.Com => "COM",
        FindingKind.UncheckedMemory => "Ungeprüfter Speicher",
        FindingKind.Service => "Windows-Dienst",
        FindingKind.Wmi => "WMI",
        FindingKind.EventLog => "Ereignisprotokoll",
        FindingKind.Environment => "Umgebung",
        FindingKind.Clipboard => "Zwischenablage",
        FindingKind.EmbeddedData => "Eingebettete Daten",
        FindingKind.BuildStep => "Build-Schritt",
        FindingKind.CiStep => "CI-Schritt",
        FindingKind.Combination => "Zusammen",
        _ => "CI-Aktion"
    };

    public static string Explain(FindingKind kind) => kind switch
    {
        FindingKind.FileWrite => "Legt eine Datei an oder ändert sie.",
        FindingKind.FileDelete => "Löscht eine Datei oder einen Ordner.",
        FindingKind.FileRead => "Öffnet eine Datei und liest ihren Inhalt.",
        FindingKind.FolderListing => "Sieht nach, welche Dateien in einem Ordner liegen.",
        FindingKind.RegistryWrite => "Ändert einen Wert in der Windows-Registry, der Datenbank, in der Windows und Programme ihre Einstellungen ablegen.",
        FindingKind.RegistryRead => "Liest einen Wert aus der Windows-Registry, der Datenbank, in der Windows und Programme ihre Einstellungen ablegen.",
        FindingKind.Network => "Spricht mit einem anderen Computer, im lokalen Netz oder im Internet.",
        FindingKind.Listens => "Wartet darauf, dass andere Computer oder Programme sich mit ihm verbinden.",
        FindingKind.Database => "Verbindet sich mit einer Datenbank, um Daten zu lesen oder abzulegen.",
        FindingKind.Process => "Startet ein anderes Programm.",
        FindingKind.Elevation => "Hat mit Administratorrechten zu tun: fordert sie an oder prüft, ob sie da sind. Ein als Administrator gestartetes Programm steht unter „Startet einen Prozess“.",
        FindingKind.Identity => "Handelt als ein Windows-Benutzerkonto oder fragt Angaben dazu ab.",
        FindingKind.Credential => "Geht mit einem Kennwort, einem Schlüssel oder einer anderen Art der Anmeldung um.",
        FindingKind.Secret => "Ein Kennwort, Schlüssel oder Token, das im Quelltext selbst steht.",
        FindingKind.Reflection => "Reflection: Code, der Teile eines Programms zur Laufzeit über ihren Namen sucht, statt sie im Quelltext zu nennen. Üblich für Einstellungen, Plug-ins und das Speichern von Daten; auch ein Weg zu verbergen, was läuft.",
        FindingKind.LoadsCode => "Lädt zur Laufzeit Programmcode, der nicht Teil der gebauten App ist.",
        FindingKind.NativeCode => "Ruft direkt Maschinencode von Windows oder einem anderen Programm auf, außerhalb der Sicherheitsprüfungen von C#.",
        FindingKind.Com => "Verwendet eine Windows-Komponente über COM, über ihren Namen oder eine im Quelltext deklarierte Schnittstelle: zum Beispiel die Firewall oder die Aufgabenplanung.",
        FindingKind.UncheckedMemory => "Arbeitet auf Speicher ohne die Typ- und Bereichsprüfungen von C#: die Prüfungen, die sonst verhindern, dass ein Fehler den falschen Speicher liest oder überschreibt.",
        FindingKind.Service => "Arbeitet mit Windows-Diensten: Programmen, die im Hintergrund laufen, ohne Fenster.",
        FindingKind.Wmi => "Fragt Windows über WMI, die Verwaltungsschnittstelle von Windows, nach dem System oder ändert es darüber.",
        FindingKind.EventLog => "Liest oder schreibt die Windows-Ereignisprotokolle, in denen Windows und Programme festhalten, was geschehen ist.",
        FindingKind.Environment => "Liest oder setzt eine Umgebungsvariable, einen benannten Wert, den Programme beim Start übernehmen.",
        FindingKind.Clipboard => "Liest oder ändert, was in der Zwischenablage liegt: das, was Sie kopiert haben.",
        FindingKind.EmbeddedData => "In die App eingebaute Daten: eine Datei oder ein Datenblock, der im Programm mitgeführt wird.",
        FindingKind.BuildStep => "Läuft, während die App gebaut wird, auf dem Computer, der sie baut.",
        FindingKind.CiStep => "Läuft auf dem Build-Server (CI), sobald Code hochgeladen wird.",
        FindingKind.CiAction => "Fremder Code, der auf dem Build-Server (CI) läuft.",
        FindingKind.Combination => "Befunde, die zusammen mehr bedeuten als jeder für sich.",
        _ => ""
    };

    public const string OutsideChecks = "Außerhalb der C#-Prüfungen";

    public const string OutsideChecksExplain =
        "Läuft außerhalb der Sicherheitsprüfungen von C#: nativer Code, COM oder Speicher ohne Typ- und Bereichsprüfung. " +
        "Für sich genommen kein Problem und manchmal nicht zu vermeiden; es braucht einen genauen Blick, weil C# hier nicht mehr prüft.";

    public const string LocalNetworkNote =
        "Lokales Netz meint Verbindungen, die der Code selbst zu lokalen Adressen und zu Freigaben in der Schreibweise \\\\Server\\Freigabe öffnet. " +
        "Ein Laufwerksbuchstabe zählt als dieser Computer; ob er mit einer Netzwerkfreigabe verbunden ist, entscheidet sich dort, wo die App läuft, nicht im Quelltext.";

    public const string LibrarySearchNote =
        "Eine native Bibliothek, die ohne vollständigen Pfad genannt ist (dwmapi.dll), sucht Windows zuerst im Ordner der App, dann in den Windows-Systemordnern, dann entlang der „PATH“-Variable des Systems. " +
        "Eine gleichnamige Bibliothek, die in dieser Reihenfolge früher liegt, wird stattdessen geladen. Das gilt für jeden nativen Aufruf ohne vollständigen Pfad; " +
        "der Scan zeigt, welche Bibliotheken aufgerufen werden, nicht, wo Windows sie findet.";

    public const string TargetNotation =
        "Ein Ziel setzt sich zusammen aus dem, womit ein Wert beginnt (der exe-Ordner, eine vom Benutzer ausgewählte Datei), und den festen Texten, die daran gefügt werden, in der Reihenfolge, in der sie im Wert stehen. " +
        "› ist ein Ordner oder eine Datei in dem, was davor steht; + ist ein Text, der an dessen Ende gehängt wird; … ist ein Teil, den der Quelltext nicht festlegt oder der der Länge wegen ausgelassen ist; {} ist ein Wert, der zur Laufzeit eingesetzt wird. " +
        "„3 Orte: a; b; …“ nennt mehrere Orte, einen für jeden Weg, auf dem der Wert zustande kommen kann; „a.txt, b.txt oder 3 weitere“ ist ein Name aus einer Liste; „passend zu *.zip“ ist ein Filter auf die Namen, die in einem Ordner gefunden werden. " +
        "„zur Laufzeit gefundene Dateien in X“ sind die Dateien, die eine Auflistung von X liefert, welche auch immer da sind; „eine Einstellung (Name)“ ist ein Teil, der aus den Einstellungen der App gelesen wird, mit seinem Standardwert, wo der Quelltext einen nennt; " +
        "„ein Name aus …“ ist ein Dateiname, der aus einem anderen Wert gebildet wird (einer ausgewählten oder einer gefundenen Datei), in dem Ordner davor; " +
        "„wo die Quelldatei beim Build lag“ ist der Ordner, den der Compiler in das Programm schreibt ([CallerFilePath]); " +
        "„Host › ein zur Laufzeit bestimmter Pfad“ ist eine Adresse, deren Host der Code prüft und deren Pfad er nicht festlegt.";

    /// <summary>The marks a finding carries beside its kind: "outside C#'s checks", "reads", "not called by the app".</summary>
    public static string Mark(string mark)
    {
        var hidden = Regex.Match(mark, @"^hidden on purpose(?: \((.*)\))?$");
        if (hidden.Success) return "absichtlich verborgen" + (hidden.Groups[1].Success ? $" ({How(hidden.Groups[1].Value) ?? hidden.Groups[1].Value})" : "");
        return mark switch
        {
            "not used in this source" => "in diesem Quelltext nicht verwendet",
            "not called by the app" => "von der App nicht aufgerufen",
            "outside C#'s checks" => "außerhalb der C#-Prüfungen",
            "reads" => "liest",
            "changes" => "ändert",
            "sends" => "sendet",
            "receives" => "empfängt",
            "runs" => "führt aus",
            _ => mark
        };
    }

    // ---- places and targets --------------------------------------------------------------------------

    private static readonly (string English, string German)[] Ways =
    [
        ("picks", "ausgewählte"), ("types", "eingegebene"), ("drops onto the window", "auf das Fenster gezogene"), ("opens it with", "beim Start übergebene"),
    ];

    private const string Way = @"(?:picks|types|drops onto the window|opens it with(?: \((?:[^()]*)\)| …)?)";

    private static readonly Regex Picked = new($@"\b(?<what>a file or folder|files) the user (?<ways>{Way}(?:(?:, | or ){Way})*)", RegexOptions.Compiled);

    private static string PickedWords(Match m)
    {
        var ways = Regex.Matches(m.Groups["ways"].Value, Way).Select(w =>
        {
            var text = w.Value;
            var with = Regex.Match(text, @"^opens it with(?<rest>.*)$");
            if (with.Success)
                return "beim Start übergebene" + with.Groups["rest"].Value.Replace("(its command line)", "(Kommandozeile)", StringComparison.Ordinal);
            return Ways.First(x => x.English == text).German;
        }).ToList();
        // One phrase without a comma of its own where there is one way, so a list of places stays readable:
        // "vom Benutzer ausgewählte Datei oder Ordner".
        return "vom Benutzer " + Oder(ways) + (m.Groups["what"].Value == "files" ? " Dateien" : " Datei oder Ordner");
    }

    /// <summary>"a, b oder c".</summary>
    private static string Oder(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " oder " + items[^1]
    };

    private static string UserFolder(Match m)
    {
        var name = m.Groups[1].Value;
        return name switch
        {
            "profile" => "Benutzerprofil",
            "Documents" => "Dokumente des Benutzers",
            _ => name + " des Benutzers"
        };
    }

    private static string NameFrom(Match m) => "ein Name aus " + (m.Groups[1].Value switch
    {
        "a file found at run time" => "einer zur Laufzeit gefundenen Datei",
        "what the user picks" => "der Auswahl des Benutzers",
        "what the user types" => "der Eingabe des Benutzers",
        "the command line" => "der Kommandozeile",
        "a setting" => "einer Einstellung",
        _ => "einem zur Laufzeit bestimmten Wert"
    });

    /// <summary>The phrases the scan builds places from, longest first: each is said in German wherever it stands.</summary>
    private static readonly (Regex Pattern, MatchEvaluator German)[] Phrases = Rules(
        (@"\b(\d+) places?: ", m => m.Groups[1].Value + (m.Groups[1].Value == "1" ? " Ort: " : " Orte: ")),
        (@"\bin (\d+) places?\b", m => "an " + m.Groups[1].Value + (m.Groups[1].Value == "1" ? " Ort" : " Orten")),
        (@", or what's found inside it", _ => ", oder was darin liegt"),
        (@", or what's(?: found(?: inside(?: it)?)?)? ?…", _ => ", oder was …"),
        (@"\bopens folders and files \(", _ => "öffnet Ordner und Dateien ("),
        (@"\bopens web pages in the browser\b", _ => "öffnet Webseiten im Browser"),
        (@"\bcommand prompt \(", _ => "Eingabeaufforderung ("),
        (@"\ba (path|host|key|program|database|target) the scan couldn't trace\b", m => m.Groups[1].Value switch
        {
            "path" => "ein Pfad, den der Scan nicht verfolgen konnte",
            "host" => "ein Host, den der Scan nicht verfolgen konnte",
            "key" => "ein Schlüssel, den der Scan nicht verfolgen konnte",
            "program" => "ein Programm, das der Scan nicht verfolgen konnte",
            "database" => "eine Datenbank, die der Scan nicht verfolgen konnte",
            _ => "ein Ziel, das der Scan nicht verfolgen konnte"
        }),
        (@"\ba fixed value in the source\b", _ => "ein fester Wert im Quelltext"),
        (@"\bnothing: null is passed here\b", _ => "nichts: hier wird null übergeben"),
        (@"\bnot determined\b", _ => "nicht ermittelt"),
        (@"\bhosts named where it pings\b", _ => "Hosts, die beim Ping genannt werden"),
        (@"\bthe administrators group\b", _ => "die Administratorengruppe"),
        (@"\bPowerShell inside the app\b", _ => "PowerShell innerhalb der App"),
        (@"\ba native function pointer\b", _ => "ein nativer Funktionszeiger"),
        (@"\bcode generated at run time\b", _ => "zur Laufzeit erzeugter Code"),
        (@"\bcode built from an expression tree\b", _ => "aus einem Ausdrucksbaum erzeugter Code"),
        (@"\bcode compiled at run time\b", _ => "zur Laufzeit kompilierter Code"),
        (@"\bcode from memory\b", _ => "Code aus dem Speicher"),
        (@"\ba COM class named at run time\b", _ => "eine zur Laufzeit benannte COM-Klasse"),
        (@"\ba type chosen at run time\b", _ => "ein zur Laufzeit gewählter Typ"),
        (@"\ba name computed at run time\b", _ => "ein zur Laufzeit berechneter Name"),
        (@"\ba local database file\b", _ => "eine lokale Datenbankdatei"),
        (@"\ba database host a connection string names\b", _ => "ein Datenbank-Host, den eine Verbindungszeichenfolge nennt"),
        (@"\ban address the code hides\b", _ => "eine Adresse, die der Code verbirgt"),
        (@"\ban address not shown in the source\b", _ => "eine Adresse, die der Quelltext nicht zeigt"),
        (@"\bthe Windows event log\b", _ => "das Windows-Ereignisprotokoll"),
        (@"\ba \.NET object handed out as a COM pointer\b", _ => "ein als COM-Zeiger herausgegebenes .NET-Objekt"),
        (@"\ba COM interface asked for by GUID\b", _ => "eine per GUID angefragte COM-Schnittstelle"),
        (@"\ba COM object saved to or loaded from a file \(IPersistFile\)", _ => "ein COM-Objekt, das in eine Datei gespeichert oder aus ihr geladen wird (IPersistFile)"),
        (@"\bExplorer's copy, move and delete \(IFileOperation\)", _ => "Kopieren, Verschieben und Löschen des Explorers (IFileOperation)"),
        (@"\bshortcut files \(\.lnk\)", _ => "Verknüpfungsdateien (.lnk)"),
        (@"\bcalls that bypass C#'s checks\b", _ => "Aufrufe, die die C#-Prüfungen umgehen"),
        (@"\bunsafe code\b", _ => "Unsafe-Code"),
        (@" \(imported by bare name\)", _ => " (mit bloßem Namen importiert)"),
        (@" \(decoded\)", _ => " (dekodiert)"),
        (@" \(assembled\)", _ => " (zusammengesetzt)"),
        (@" \(the app's own class\)", _ => " (die eigene Klasse der App)"),
        (@" › keys decided while it runs\b", _ => " › zur Laufzeit bestimmte Schlüssel"),
        (@"\b([\d,.]+) bytes of binary data\b", m => m.Groups[1].Value + " Bytes Binärdaten"),
        (@"\ba WMI class\b", _ => "eine WMI-Klasse"),
        (@"\ban address from ", _ => "eine Adresse aus "),
        (@"\bweb pages on ", _ => "Webseiten auf "),
        (@"\bfiles found at run time in a folder\b", _ => "zur Laufzeit in einem Ordner gefundene Dateien"),
        (@"\bfiles found at run time in ", _ => "zur Laufzeit gefundene Dateien in "),
        (@"\ba name taken from (a file found at run time|what the user picks|what the user types|the command line|a setting(?! \()|a value decided while it runs)", NameFrom),
        (@"\ba name made from a (SHA-\d+|MD5|SHA1) of the address\b", m => $"ein Name aus einem {m.Groups[1].Value} der Adresse"),
        (@"\ba name made from a (SHA-\d+|MD5|SHA1) of ", m => $"ein Name aus einem {m.Groups[1].Value} von "),
        (@"\ba name that includes a (SHA-\d+|MD5|SHA1) of the address\b", m => $"ein Name, der einen {m.Groups[1].Value} der Adresse enthält"),
        (@"\ba name that includes a (SHA-\d+|MD5|SHA1) of ", m => $"ein Name, der einen {m.Groups[1].Value} enthält von "),
        (@"\ban address decided while it runs, ending in ", _ => "eine zur Laufzeit bestimmte Adresse, endet auf "),
        (@"\ban address decided while it runs\b", _ => "eine zur Laufzeit bestimmte Adresse"),
        (@"\baddresses decided while it runs\b", _ => "zur Laufzeit bestimmte Adressen"),
        (@"\ban address from a setting \(", _ => "eine Adresse aus einer Einstellung ("),
        (@"\ba path decided while it runs\b", _ => "ein zur Laufzeit bestimmter Pfad"),
        (@"\ba setting \(([^()]*)\), by default ", m => $"eine Einstellung ({m.Groups[1].Value}), standardmäßig "),
        (@"\ba setting \(", _ => "eine Einstellung ("),
        (@"\ba value set at run time \(", _ => "ein zur Laufzeit gesetzter Wert ("),
        (@"\ba value read from the registry\b", _ => "ein aus der Registry gelesener Wert"),
        (@"\bnames found in the registry at run time\b", _ => "zur Laufzeit in der Registry gefundene Namen"),
        (@"\bpicked in a list \(", _ => "in einer Liste ausgewählt ("),
        (@"\bwhere its source file was when it was built\b", _ => "wo die Quelldatei beim Build lag"),
        (@"\bwhat the user types\b", _ => "eine Eingabe des Benutzers"),
        (@"\ba path the user types\b", _ => "ein vom Benutzer eingegebener Pfad"),
        (@"\bwhat a program it starts prints\b", _ => "die Ausgabe eines gestarteten Programms"),
        (@"\bwhat a Windows event log entry says\b", _ => "der Inhalt eines Eintrags im Windows-Ereignisprotokoll"),
        (@"\buser's Startup folder \(starts with Windows\)", _ => "Autostart-Ordner des Benutzers (startet mit Windows)"),
        (@"\buser's (AppData \((?:Local|Roaming)\)|[A-Z][A-Za-z]*|profile)", UserFolder),
        (@"\ba known user folder\b", _ => "ein bekannter Benutzerordner"),
        (@"\bWindows fonts folder\b", _ => "Windows-Schriftartenordner"),
        (@"\bWindows folder\b", _ => "Windows-Ordner"),
        (@"\ball users' Startup folder \(starts with Windows\)", _ => "Autostart-Ordner aller Benutzer (startet mit Windows)"),
        (@"\bStartup folder \(starts with Windows\)", _ => "Autostart-Ordner (startet mit Windows)"),
        (@"\ba system folder\b", _ => "ein Systemordner"),
        (@"\bthe drive's root\b", _ => "das Stammverzeichnis des Laufwerks"),
        (@"\ba drive's root\b", _ => "das Stammverzeichnis eines Laufwerks"),
        (@"\ba drive found at run time\b", _ => "ein zur Laufzeit gefundenes Laufwerk"),
        (@"\ba fixed path\b", _ => "ein fester Pfad"),
        (@"\bnetwork share\b", _ => "Netzwerkfreigabe"),
        (@"\bworking folder\b", _ => "Arbeitsordner"),
        (@"\btemp folder\b", _ => "Temp-Ordner"),
        (@"\bexe folder\b", _ => "exe-Ordner"),
        (@"\bits own exe\b", _ => "die eigene exe"),
        (@"\bthe command line\b", _ => "die Kommandozeile"),
        (@"\bthe clipboard\b", _ => "die Zwischenablage"),
        (@"\benvironment variable ", _ => "Umgebungsvariable "),
        (@"\bplaces the scan didn't trace\b", _ => "Orte, die der Scan nicht verfolgt hat"),
        (@"\bplaces only tests reach\b", _ => "Orte, die nur Tests erreichen"),
        (@"\(one ending in ", _ => "(eine endet auf "),
        (@"\((\d+) ending in ", m => $"({m.Groups[1].Value} enden auf "),
        (@"\bnot traced\b", _ => "nicht verfolgt"),
        (@"\bonly tests reach it\b", _ => "nur Tests erreichen es"),
        (@"\bunchecked memory\b", _ => "ungeprüfter Speicher"),
        (@"\bWindows' spell checker\b", _ => "die Rechtschreibprüfung von Windows"),
        (@"\ba COM object behind a pointer\b", _ => "ein COM-Objekt hinter einem Zeiger"),
        (@"\ba port set elsewhere\b", _ => "ein anderswo gesetzter Port"),
        (@"\ba property of (\w+), by name\b", m => $"eine Eigenschaft von {m.Groups[1].Value}, über ihren Namen"),
        (@"\ba type (\w+)'s properties declare\b", m => $"ein Typ, den die Eigenschaften von {m.Groups[1].Value} deklarieren"),
        (@"\ba user name\b", _ => "ein Benutzername"),
        (@"\bthe proxy\b", _ => "der Proxy"),
        (@"\bthe server it talks to\b", _ => "der Server, mit dem es spricht"),
        (@"\bthe whole app\b", _ => "die ganze App"),
        (@"\bthis computer's own name\b", _ => "der eigene Name dieses Computers"),
        (@"\ba large value built at ", _ => "ein großer Wert, aufgebaut in "),
        // Cut short for length, with the mark the scan puts there: the German says as much as is left.
        (@"\ba name (?:taken|made|that)[^›;]*…", _ => "ein Name aus …"),
        (@"\ba(?: [a-z]+)* [a-z]*…", _ => "…"),
        (@"\bfiles found in a folder at run time\b", _ => "zur Laufzeit in einem Ordner gefundene Dateien"),
        (@"\ba file found at run time\b", _ => "eine zur Laufzeit gefundene Datei"),
        (@"\bwhat the user picks\b", _ => "die Auswahl des Benutzers"),
        (@"\ba value decided while it runs\b", _ => "ein zur Laufzeit bestimmter Wert"),
        (@" matching (?=[*\w.{}\[\]-])", _ => ", passend zu "),
        (@" or (\d+) more\b", m => $" oder {m.Groups[1].Value} weitere"),
        (@" and (\d+) more\b", m => $" und {m.Groups[1].Value} weitere"),
        (@"(?<=\S) or (?=\S)", _ => " oder "));

    private static (Regex, MatchEvaluator)[] Rules(params (string Pattern, MatchEvaluator German)[] rules) =>
        rules.Select(r => (new Regex(r.Pattern, RegexOptions.Compiled), r.German)).ToArray();

    /// <summary>
    /// A place or a target as the scan writes it, in German: "temp folder › scan- + … + .zip" reads
    /// "Temp-Ordner › scan- + … + .zip". The signs (›, +, …, {}) and every name from the source stay.
    /// </summary>
    public static string Place(string text)
    {
        text = Picked.Replace(text, PickedWords);
        foreach (var (pattern, german) in Phrases) text = pattern.Replace(text, german);
        return text;
    }

    /// <summary>A list as the Overview writes it: "a, b and c", "a, b and 3 more".</summary>
    private static string PlaceList(string text) =>
        Regex.Replace(Place(text), @"(?<=\S) and (?=\S)", " und ");

    // ---- the Overview --------------------------------------------------------------------------------

    /// <summary>A finding's note in German, where it has a German form; null where it doesn't (yet).</summary>
    public static string? Note(string note) => note switch
    {
        Names.NewAccountsNote => "Das ist das Profil, das Windows für jedes neue Benutzerkonto kopiert (C:\\Users\\Default): Jedes danach angelegte Konto beginnt mit dieser Änderung.",
        Names.SystemAccountNote => "HKEY_USERS\\.DEFAULT ist das eigene Profil des Systemkontos, das der Anmeldebildschirm verwendet. Trotz des Namens ist es nicht die Vorlage für neue Benutzer.",
        _ => null
    };

    public const string DeclaredIsNotSafe = "Eine README sagt, dass der Autor es so gemeint hat, nicht, dass es sicher ist.";

    /// <summary>What the README says about a combination, in German. It is said from the declaration itself, so it always has a German form.</summary>
    public static string Declared(Declaration d) => d.Kind switch
    {
        DeclarationKind.Declared => $"Erklärt in {d.File}, Zeile {d.Line}: „{d.Quote}“"
            + (d.Gaps.Count == 0 ? "" : $" Nicht genannt: {string.Join(d.Gaps.Count == 2 ? " oder " : ", ", d.Gaps.Select(Combined.AreaInGerman))}."),
        DeclarationKind.Mentioned => $"{d.File} erwähnt {d.Word} (Zeile {d.Line}), erklärt es aber nicht in einem Abschnitt „{Combined.SectionHeading}“.",
        DeclarationKind.NotFound => d.NoReadme ? "Das Repo hat keine README." : "In der README oder der Dokumentation nicht erklärt.",
        _ => d.Quote is { } q && q.StartsWith("A README can't make this safe", StringComparison.Ordinal)
            ? "Eine README kann das nicht sicher machen: Was immer ein anderes Programm dort ablegt, läuft mit Administratorrechten."
            : "Verborgener Code lässt sich nicht wegerklären: Er muss selbst gelesen werden."
    };

    /// <summary>What kind of file a black box is, in German; null where the kind has no German form.</summary>
    public static string? BoxKind(string kind)
    {
        switch (kind)
        {
            case "Windows executable or library (PE)": return "Ausführbare Windows-Datei oder Bibliothek (PE)";
            case "Windows executable or library (PE header beyond the first 4 KB, not checked)": return "Ausführbare Windows-Datei oder Bibliothek (PE-Header hinter den ersten 4 KB, nicht geprüft)";
            case "Starts with MZ, but not a valid Windows executable (too small or malformed)": return "Beginnt mit MZ, ist aber keine gültige ausführbare Windows-Datei (zu klein oder fehlerhaft)";
            case "Linux executable or library (ELF)": return "Ausführbare Linux-Datei oder Bibliothek (ELF)";
            case "macOS executable or library (Mach-O)": return "Ausführbare macOS-Datei oder Bibliothek (Mach-O)";
            case "Java class or macOS universal binary": return "Java-Klasse oder universelle macOS-Binärdatei";
            case "WebAssembly module": return "WebAssembly-Modul";
        }
        var m = Regex.Match(kind, @"^(Archive|Compiled code) \((.+)\)$");
        return m.Success ? (m.Groups[1].Value == "Archive" ? "Archiv" : "Kompilierter Code") + $" ({m.Groups[2].Value})" : null;
    }

    /// <summary>The headline of a report with one combination names it: said with that combination's German title.</summary>
    public static string Headline(string headline, IReadOnlyList<Combination> combinations)
    {
        if (combinations.Count != 1 || combinations[0].TitleDe is not { } title || !headline.StartsWith(combinations[0].Title + ": ", StringComparison.Ordinal))
            return Headline(headline);
        var parts = headline[(combinations[0].Title.Length + 2)..].TrimEnd('.').Split("; ").Select(HeadlinePart).ToList();
        return parts.Any(p => p is null) ? headline : $"{title}: {string.Join("; ", parts)}.";
    }

    public static string Headline(string headline)
    {
        if (headline == Combined.NothingCombines)
            return "Keine Einzelbefunde, die in ihrer Kombination ein relevantes Bild ergeben würden (soweit der Scan dies sichtbar machen kann).";
        // "8 combinations of findings that add up to something relevant: 6 a README could declare, none declared, 2 only mentioned; plus 2 that can't be declared away."
        var counted = Regex.Match(headline, @"^(\d+) combinations of findings that add up to something relevant: (.*)\.$");
        if (!counted.Success) return headline;   // one combination is named by its title, which has no German form yet
        var parts = counted.Groups[2].Value.Split("; ").Select(HeadlinePart).ToList();
        return parts.Any(p => p is null) ? headline
            : $"{counted.Groups[1].Value} Kombinationen von Befunden, die ein relevantes Bild ergeben: {string.Join("; ", parts)}.";
    }

    /// <summary>One part of the counted headline; null when it has no German form.</summary>
    private static string? HeadlinePart(string part)
    {
        var plus = Regex.Match(part, @"^plus (\d+) that can't be declared away$");
        if (plus.Success) return $"dazu {plus.Groups[1].Value}, die sich nicht wegerklären lassen";
        if (part == "none can be declared away") return "keine lässt sich wegerklären";
        if (part == "it can't be declared away") return "das lässt sich nicht wegerklären";
        if (part == "declared in the README") return "in der README erklärt";
        if (part == "one line doesn't name everything the code does") return "eine Zeile nennt nicht alles, was der Code tut";
        var lines = Regex.Match(part, @"^(\d+) lines don't name everything the code does$");
        if (lines.Success) return $"{lines.Groups[1].Value} Zeilen nennen nicht alles, was der Code tut";

        var m = Regex.Match(part, @"^(?:(?<could>\d+) a README could declare, (?<but>but )?)?(?<rest>.*)$");
        string could = m.Groups["could"].Success ? $"{m.Groups["could"].Value} könnte eine README erklären, " + (m.Groups["but"].Success ? "aber " : "") : "";
        var rest = m.Groups["rest"].Value;
        string? mentioned = null;
        var tail = Regex.Match(rest, @"^(?<head>.*?), (?:(?<n>\d+) only mentioned|(?<all>both |all )?only mentioned in the README or docs)$");
        if (tail.Success)
        {
            rest = tail.Groups["head"].Value;
            mentioned = tail.Groups["n"].Success ? $", {tail.Groups["n"].Value} nur erwähnt"
                : tail.Groups["all"].Value == "both " ? ", beide nur in der README oder der Dokumentation erwähnt"
                : tail.Groups["all"].Value == "all " ? ", alle nur in der README oder der Dokumentation erwähnt"
                : ", nur in der README oder der Dokumentation erwähnt";
        }
        var declared = Regex.Match(rest, @"^(\d+) declared$");
        string? said = rest switch
        {
            "the repo has no README" => "das Repo hat keine README",
            "declared in the README" => "in der README erklärt",
            "all declared in the README" => "alle in der README erklärt",
            "not declared" => "nicht erklärt",
            "none declared" => "keine erklärt",
            _ => declared.Success ? $"{declared.Groups[1].Value} erklärt" : null
        };
        return said is null ? null : could + said + mentioned;
    }

    public static string Question(string question) => question switch
    {
        "Does it need administrator rights?" => "Braucht es Administratorrechte?",
        "Does it start on its own?" => "Startet es von selbst?",
        Overview.MachineWideQuestion => "Ändert es etwas für alle Benutzer oder an den Einstellungen des Computers?",
        "Does it go on the internet?" => "Geht es ins Internet?",
        "Is anything hidden in the code?" => "Ist im Code etwas verborgen?",
        "Does it step outside C#'s safety checks?" => "Verlässt es die Sicherheitsprüfungen von C#?",
        "Does the README say what it changes?" => "Sagt die README, was es ändert?",
        _ => question
    };

    /// <summary>The word in the coloured field before an answer.</summary>
    public static string Standing(string word) => word switch
    {
        "Read first" => "Zuerst lesen",
        "Worth knowing" => "Wissenswert",
        "Nothing found" => "Nichts gefunden",
        "Partly declared" => "Teilweise erklärt",
        "Declared in the README" => "In der README erklärt",
        "Mentioned, not declared" => "Erwähnt, nicht erklärt",
        "Not declared" => "Nicht erklärt",
        "Can't be declared" => "Nicht erklärbar",
        _ => word
    };

    private const string Careful =
        "None of that is wrong in itself, and some of it can't be avoided; these are the passages to read carefully, because C# no longer checks them.";

    private const string CarefulGerman =
        "Nichts davon ist für sich genommen ein Problem, und manches lässt sich nicht vermeiden; das sind die Stellen, die man genau lesen muss, weil C# sie nicht mehr prüft.";

    /// <summary>One part of "it calls into 2 native libraries (a.dll, b.dll)", "it uses … through COM in 4 places (…)"; null when it has no German form.</summary>
    private static string? OutsidePart(string part)
    {
        var native = Regex.Match(part, @"^it calls into (\d+) native librar(?:y|ies) \(([^()]*)\)(, for the window's appearance only)?$");
        if (native.Success)
            return $"es ruft {native.Groups[1].Value} native {(native.Groups[1].Value == "1" ? "Bibliothek" : "Bibliotheken")} auf ({PlaceList(native.Groups[2].Value)})"
                   + (native.Groups[3].Success ? ", nur für das Aussehen des Fensters" : "");
        var com = Regex.Match(part, @"^it uses Windows components through COM in (\d+) places? \((.*)\)$");
        if (com.Success)
            return $"es verwendet Windows-Komponenten über COM an {com.Groups[1].Value} {(com.Groups[1].Value == "1" ? "Stelle" : "Stellen")} ({PlaceList(com.Groups[2].Value)})";
        var memory = Regex.Match(part, @"^it works on memory without C#'s type or bounds checks in (\d+) places?$");
        if (memory.Success)
            return $"es arbeitet an {memory.Groups[1].Value} {(memory.Groups[1].Value == "1" ? "Stelle" : "Stellen")} auf Speicher ohne die Typ- und Bereichsprüfungen von C#";
        return null;
    }

    /// <summary>
    /// An answer of the Overview in German, or the English one where it has no German form yet: an answer is said
    /// in one language, never in two.
    /// </summary>
    public static string Answer(string answer) => Answer(answer, []);

    /// <summary>An answer in German, with the report's combinations: the answers made from them are said from their German forms.</summary>
    public static string Answer(string answer, IReadOnlyList<Combination> combinations)
    {
        switch (answer)
        {
            case "No: nothing in the source asks for them.": return "Nein: Nichts im Quelltext fordert sie an.";
            case "Yes: it asks Windows for them when it starts (requireAdministrator).": return "Ja: Es fordert sie beim Start von Windows an (requireAdministrator).";
            case "Yes: it asks Windows for them when it starts, where the user has them (highestAvailable).": return "Ja: Es fordert sie beim Start von Windows an, wenn der Benutzer sie hat (highestAvailable).";
            case "No: no scheduled task, service, Run key or Startup entry found.":
                return "Nein: keine geplante Aufgabe, kein Dienst, kein Autostart-Eintrag in der Registry und kein Eintrag im Autostart-Ordner gefunden.";
            case "No: it changes nothing for all users and nothing in the computer's own settings.": return "Nein: Es ändert nichts für alle Benutzer und nichts an den globalen Computereinstellungen.";
            case "No: no network connection found, to the internet or the local network.": return "Nein: keine Netzwerkverbindung gefunden, weder ins Internet noch ins lokale Netz.";
            case "No: nothing is written to be hard to read, and the source shows what everything does or who decides it.":
                return "Nein: Nichts ist so geschrieben, dass es schwer zu lesen wäre, und der Quelltext zeigt bei allem, was es tut oder wer darüber entscheidet.";
            case "No: no native code, no COM and no unchecked memory in the source.": return "Nein: kein nativer Code, kein COM und kein ungeprüfter Speicher im Quelltext.";
            case "Nothing here a README could declare.": return "Hier gibt es nichts, was eine README erklären könnte.";
        }

        var untraced = Regex.Match(answer, @"^No: nothing is written to be hard to read\. For (\d+) places? the scan didn't find what decides (?:it|them); read (?:it|those) to finish the trace\.$");
        if (untraced.Success)
        {
            bool one = untraced.Groups[1].Value == "1";
            return $"Nein: Nichts ist so geschrieben, dass es schwer zu lesen wäre. Bei {untraced.Groups[1].Value} {(one ? "Stelle" : "Stellen")} hat der Scan nicht gefunden, was darüber entscheidet; "
                   + $"{(one ? "diese" : "diese")} lesen, um die Spur zu Ende zu verfolgen.";
        }

        var onlyLocal = Regex.Match(answer, @"^Not the internet: it connects only inside the local network(?: \((.*)\))?\.$");
        if (onlyLocal.Success && (!onlyLocal.Groups[1].Success || !StillEnglish(PlaceList(onlyLocal.Groups[1].Value))))
            return "Nicht ins Internet: Es verbindet sich nur im lokalen Netz" + (onlyLocal.Groups[1].Success ? $" ({PlaceList(onlyLocal.Groups[1].Value)})" : "") + ".";

        var sends = Regex.Match(answer, @"^Yes: it sends to ([^;]+)\.$");
        if (sends.Success) return $"Ja: Es sendet an {PlaceList(sends.Groups[1].Value)}.";

        var maybe = Regex.Match(answer, @"^Possibly: it connects to addresses decided while it runs: (.*)\. They could be on the internet or on the local network\.$");
        if (maybe.Success)
            return $"Möglicherweise: Es verbindet sich mit Adressen, die zur Laufzeit bestimmt werden: {PlaceList(maybe.Groups[1].Value)}. Sie können im Internet oder im lokalen Netz liegen.";

        var outside = Regex.Match(answer, @"^Yes: (.*?)\. " + Regex.Escape(Careful) + "$");
        if (outside.Success)
        {
            var parts = outside.Groups[1].Value.Split("; ").Select(OutsidePart).ToList();
            if (parts.All(p => p is not null))
            {
                var said = string.Join("; ", parts);
                return "Ja: " + char.ToUpperInvariant(said[0]) + said[1..] + ". " + CarefulGerman;
            }
        }
        return MoreAnswers(answer, combinations) ?? answer;
    }

    public static string Area(string area) => area switch
    {
        "Registry" => "Registry",
        "Group policy" => "Gruppenrichtlinie",
        "Files" => "Dateien",
        "Internet" => "Internet",
        "Local network" => "Lokales Netz",
        "Internet or local network" => "Internet oder lokales Netz",
        "Programs" => "Programme",
        _ => area
    };

    public static string Reach(string reach) => reach switch
    {
        Overview.MachineWideReach => "alle Benutzer und Computereinstellungen",
        "your account" => "Ihr Konto",
        "its own folder" => "der eigene Ordner",
        "addresses outside the local network" => "Adressen außerhalb des lokalen Netzes",
        "local addresses, shares, sockets, listening" => "lokale Adressen, Freigaben, Sockets, wartende Verbindungen",
        "address decided while it runs" => "Adresse wird zur Laufzeit bestimmt",
        "system tools" => "Systemwerkzeuge",
        "other programs" => "andere Programme",
        "code it loads" => "Code, den es lädt",
        _ => reach
    };

    public static string Tech(string tech) => tech switch
    {
        "machine policy" => "Computerrichtlinie",
        "user policy" => "Benutzerrichtlinie",
        "your profile, documents, temp" => "Ihr Profil, Dokumente, Temp",
        "next to the exe" => "neben der exe",
        "Assembly.Load and the like" => "Assembly.Load und Ähnliches",
        // The network's lines say in brackets what the files' lines say after the comma.
        _ => Reach(tech)
    };

    private static string Verb(string verb) => verb switch
    {
        "reads" => "liest",
        "changes" => "ändert",
        "starts" => "startet",
        "loads" => "lädt",
        "sends" => "sendet",
        "receives" => "empfängt",
        "connects" => "verbindet",
        "listens" => "wartet auf Verbindungen",
        _ => verb
    };

    private static readonly Regex EnglishWords = new(
        @"(?<![\w.\\/$'’-])(?:the|that|with|from|its|what|which|when|where|while|opens|turns|starts|programs|settings|more"
        + @"|a|of|to|at|by|for|as|is|are|it|not|here|this|only|any|own|another|and|one|ending|places|code|file|files|folder|memory|calls|value|values|name|names|key|keys|user"
        + @"|found|read|written|decided|computed|chosen|known|shown|passed|named|handed|asked|built|made|taken)(?![\w.\\/'’-])", RegexOptions.Compiled);

    private static readonly Regex Separators = new(@" › | \+ |; |, |: | \(|\)", RegexOptions.Compiled);

    /// <summary>
    /// True when a text still holds English words after it was put into German: it has parts with no German form
    /// yet. A part that is one word alone (a folder called "files", a program called "code") is a name, not English.
    /// </summary>
    public static bool StillEnglish(string text) =>
        Separators.Split(text).Any(part => part.Trim() is { } p && p.Contains(' ') && EnglishWords.IsMatch(p));

    private static readonly (string English, string German)[] RowPhrases =
    [
        ("programs that start with Windows", "Programme, die mit Windows starten"),
        ("Windows Firewall settings", "Einstellungen der Windows-Firewall"),
        ("Microsoft Defender settings", "Einstellungen von Microsoft Defender"),
        ("file types and protocols", "Dateitypen und Protokolle"),
        ("Windows services", "Windows-Dienste"),
        ("audit settings", "Überwachungseinstellungen"),
        ("User Account Control", "Benutzerkontensteuerung"),
        ("Remote Desktop settings", "Remotedesktop-Einstellungen"),
        ("installed programs", "installierte Programme"),
        ("scheduled tasks", "geplante Aufgaben"),
        ("keys decided while it runs", "zur Laufzeit bestimmte Schlüssel"),
        ("scripts decided while it runs", "zur Laufzeit bestimmte Skripte"),
        ("programs or files the scan didn't trace", "Programme oder Dateien, die der Scan nicht verfolgt hat"),
        ("programs started through native code (", "über nativen Code gestartete Programme ("),
        ("network and firewall settings (", "Netzwerk- und Firewall-Einstellungen ("), ("the registry (", "die Registry ("), ("boot settings (", "Starteinstellungen ("),
        ("file permissions (", "Dateiberechtigungen ("), ("file ownership (", "Dateibesitz ("), ("restore points (", "Wiederherstellungspunkte ("),
        ("event logs (", "Ereignisprotokolle ("), ("disks (", "Datenträger ("), ("Windows features (", "Windows-Features ("), ("installs software (", "installiert Software ("),
        ("shuts down or restarts (", "fährt herunter oder startet neu ("), ("users, shares and services (", "Benutzer, Freigaben und Dienste ("), ("drivers (", "Treiber ("),
        ("the file system (", "das Dateisystem ("), ("network settings (", "Netzwerkeinstellungen ("), ("system information (", "Systeminformationen ("),
        ("certificates (", "Zertifikate ("), ("background downloads (", "Downloads im Hintergrund ("), ("applies group policy (", "wendet Gruppenrichtlinien an ("),
        ("security policy (", "Sicherheitsrichtlinie ("), ("audit policy (", "Überwachungsrichtlinie ("), ("local group policy (", "lokale Gruppenrichtlinie ("),
        ("starts another program (", "startet ein anderes Programm ("),
    ];

    /// <summary>The plain words a row of the first page uses for keys, programs and what is sent.</summary>
    private static string RowWords(string text)
    {
        foreach (var (english, german) in RowPhrases) text = text.Replace(english, german, StringComparison.Ordinal);
        foreach (var (english, german) in Items) text = text.Replace("(" + english + ")", "(" + german + ")", StringComparison.Ordinal);
        // "turns off Windows Firewall for all profiles (netsh)": a command in plain words, before the program in brackets.
        foreach (var (english, german) in CommandWords)
            text = text.Replace(char.ToLowerInvariant(english[0]) + english[1..] + " (", char.ToLowerInvariant(german[0]) + german[1..] + " (", StringComparison.Ordinal);
        return text;
    }

    /// <summary>
    /// "reads 4: a, b and 3 more" as "liest 4: a, b und 3 weitere". Where the list holds words with no German form
    /// yet, the whole line stays as the scan wrote it.
    /// </summary>
    public static string Line(OverviewCell cell)
    {
        var list = RowWords(PlaceList(cell.Text));
        return StillEnglish(list) ? cell.Line : $"{Verb(cell.Verb)} {cell.Count}" + (list.Length > 0 ? ": " + list : "");
    }
}
