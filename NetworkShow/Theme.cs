using System.Drawing.Text;

namespace NetworkShow;

/// <summary>Cyberpunk palette and fonts shared by the widget and the tray icon.</summary>
internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(7, 8, 15);
    public static readonly Color Grid = Color.FromArgb(13, 20, 34);
    public static readonly Color Line = Color.FromArgb(30, 52, 76);
    public static readonly Color Cyan = Color.FromArgb(0, 240, 255);
    public static readonly Color Magenta = Color.FromArgb(255, 42, 109);
    public static readonly Color Yellow = Color.FromArgb(252, 238, 10);
    public static readonly Color Text = Color.FromArgb(228, 251, 255);
    public static readonly Color Dim = Color.FromArgb(92, 132, 165);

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
