using System.Drawing.Text;

namespace NetworkShow;

/// <summary>Cyberpunk palette and fonts shared by the widget and the tray icon.</summary>
internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(7, 8, 15);
    public static readonly Color Grid = Color.FromArgb(13, 20, 34);
    public static readonly Color Line = Color.FromArgb(86, 44, 110);
    public static readonly Color Red = ColorTranslator.FromHtml("#cf2b2b");
    public static readonly Color Yellow = ColorTranslator.FromHtml("#fcea51");
    public static readonly Color Purple = ColorTranslator.FromHtml("#7b369e");
    public static readonly Color Text = Color.FromArgb(255, 243, 235);
    public static readonly Color Dim = Color.FromArgb(150, 118, 158);

    private static readonly Lazy<string> heading = new(() => Pick("Bahnschrift SemiBold Condensed", "Bahnschrift", "Segoe UI"));
    private static readonly Lazy<string> mono = new(() => Pick("Cascadia Mono", "Consolas", "Courier New"));

    /// <summary>Condensed sans for titles and adapter names (ships with Windows 10 1709+).</summary>
    public static string HeadingFamily => heading.Value;

    /// <summary>Monospace for addresses and data readouts.</summary>
    public static string MonoFamily => mono.Value;

    private static string Pick(params string[] names)
    {
        using var installed = new InstalledFontCollection();
        var available = installed.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.FirstOrDefault(available.Contains) ?? names[^1];
    }
}
