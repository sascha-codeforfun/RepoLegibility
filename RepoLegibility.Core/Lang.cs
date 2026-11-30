using System.Globalization;

namespace RepoLegibility.Core;

/// <summary>The languages a report can be written in. The window and the AI report are English.</summary>
public enum ReportLanguage
{
    English,
    German
}

/// <summary>
/// The language the report is being written in, for the thread that writes it. The scan itself is always English:
/// its findings, keys, scopes and grades are made once, and a German report says the same findings in German.
/// So a German and an English report of one zip can be laid side by side, key by key.
/// </summary>
public static class Lang
{
    [ThreadStatic] private static ReportLanguage _now;

    public static ReportLanguage Now => _now;
    public static bool German => _now == ReportLanguage.German;

    /// <summary>The English text, or the German one while a German report is written.</summary>
    public static string T(string english, string german) => German ? german : english;

    /// <summary>German where Windows shows its own texts in German, English anywhere else.</summary>
    public static ReportLanguage OfWindows =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? ReportLanguage.German : ReportLanguage.English;

    /// <summary>
    /// Writes in a language until disposed. A German report also writes its numbers the German way (1.234 lines,
    /// 0,6 per 1.000), whatever Windows is set to; an English one keeps the numbers as Windows writes them.
    /// </summary>
    public static IDisposable Use(ReportLanguage language) => new Scope(language);

    private sealed class Scope : IDisposable
    {
        private readonly ReportLanguage _before = _now;
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

        public Scope(ReportLanguage language)
        {
            _now = language;
            if (language == ReportLanguage.German) CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        }

        public void Dispose()
        {
            _now = _before;
            CultureInfo.CurrentCulture = _culture;
        }
    }
}
