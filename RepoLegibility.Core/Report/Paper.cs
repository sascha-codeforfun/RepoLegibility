using AccessibleDocWriter.Core.Model;

namespace RepoLegibility.Core.Report;

/// <summary>
/// The report's colours: dark text on white, marks as light fields that survive greyscale printing.
/// Paper isn't the screen, so the dark theme's colours don't apply here. Every pair of text and field
/// keeps a contrast of at least 4.5 to 1, and no colour says anything its word doesn't say too.
/// </summary>
internal static class Paper
{
    public static readonly Rgb Ink = new(0x1A, 0x1A, 0x1A);
    public static readonly Rgb Muted = new(0x55, 0x5B, 0x66);
    public static readonly Rgb Rule = new(0xD0, 0xD5, 0xDD);
    public static readonly Rgb CardBack = new(0xF3, 0xF5, 0xF8);
    public static readonly Rgb CodeBack = new(0xE9, 0xEC, 0xF1);
    public static readonly Rgb HeadBack = new(0xE3, 0xEA, 0xF2);
    public static readonly Rgb Link = new(0x1F, 0x4E, 0xA8);
    public static readonly Rgb FocusBack = new(0xFF, 0xF2, 0xB3);

    // Obscured: written so it can't be read. Red, read first.
    public static readonly Rgb ObscuredBack = new(0xFC, 0xDE, 0xDE);
    public static readonly Rgb ObscuredInk = new(0x9B, 0x12, 0x12);
    public static readonly Rgb OpaqueBack = new(0xFD, 0xE4, 0xD3);
    public static readonly Rgb OpaqueInk = new(0x8A, 0x3B, 0x00);
    public static readonly Rgb PartlyBack = new(0xFE, 0xF0, 0xC0);
    public static readonly Rgb PartlyInk = new(0x6E, 0x52, 0x00);
    // Untraced isn't a verdict on the code: neutral slate, neither warning nor pass.
    public static readonly Rgb UntracedBack = new(0xE3, 0xE7, 0xEE);
    public static readonly Rgb UntracedInk = new(0x34, 0x40, 0x54);
    public static readonly Rgb ClearBack = new(0xE6, 0xF4, 0xEA);
    public static readonly Rgb ClearInk = new(0x16, 0x65, 0x34);
    public static readonly Rgb AdminInk = new(0x8B, 0x10, 0x10);

    public static (Rgb Back, Rgb Ink) Of(Legibility legibility) => legibility switch
    {
        Legibility.Obscured => (ObscuredBack, ObscuredInk),
        Legibility.Opaque => (OpaqueBack, OpaqueInk),
        Legibility.PartlyClear => (PartlyBack, PartlyInk),
        Legibility.Untraced => (UntracedBack, UntracedInk),
        _ => (ClearBack, ClearInk)
    };
}
