using System.Drawing.Text;

namespace NetworkShow;

/// <summary>
/// A named colour scheme for the widget and tray icon. Colours are given by role, so a new
/// theme is one more entry in <see cref="All"/>; the renderer never names a specific colour.
/// </summary>
internal sealed record Theme
{
    /// <summary>Key used in settings.json (case-insensitive).</summary>
    public required string Name { get; init; }

    /// <summary>Label shown in the tray menu.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Heading above the banner, or null for no heading (the banner then leads the header).</summary>
    public string? Title { get; init; }

    public required Color Background { get; init; }
    public required Color Grid { get; init; }

    /// <summary>Rules and row separators.</summary>
    public required Color Line { get; init; }

    /// <summary>Frame, adapter names, IP glow, scan beam, cursor; right-hand ghost of the colour split.</summary>
    public required Color Primary { get; init; }

    /// <summary>Top-right accent bars, left-hand ghost of the colour split, glitch tint.</summary>
    public required Color Secondary { get; init; }

    /// <summary>ONLINE status, row numbers, interface count, bottom-left bar.</summary>
    public required Color Accent { get; init; }

    /// <summary>NO LINK / ERROR status and the no-interfaces message.</summary>
    public required Color Alert { get; init; }

    /// <summary>The NE TECH ASCII banner.</summary>
    public required Color Banner { get; init; }

    /// <summary>IP addresses.</summary>
    public required Color Text { get; init; }

    /// <summary>Labels and footer text.</summary>
    public required Color Dim { get; init; }

    /// <summary>Opacity of adapter names, 0–1.</summary>
    public float NameOpacity { get; init; } = 1f;

    /// <summary>Red, yellow and purple, no heading.</summary>
    public static readonly Theme Crimson = new()
    {
        Name = "crimson",
        DisplayName = "Crimson",
        Background = Color.FromArgb(7, 8, 15),
        Grid = Color.FromArgb(13, 20, 34),
        Line = Color.FromArgb(86, 44, 110),
        Primary = ColorTranslator.FromHtml("#cf2b2b"),
        Secondary = ColorTranslator.FromHtml("#7b369e"),
        Accent = ColorTranslator.FromHtml("#fcea51"),
        Alert = ColorTranslator.FromHtml("#cf2b2b"),
        Banner = ColorTranslator.FromHtml("#cf2b2b"),
        Text = Color.FromArgb(255, 243, 235),
        Dim = Color.FromArgb(150, 118, 158),
    };

    /// <summary>Cyan, magenta and yellow with the NETWORK//SHOW heading.</summary>
    public static readonly Theme Neon = new()
    {
        Name = "neon",
        DisplayName = "Neon",
        Title = "NETWORK//SHOW",
        Background = Color.FromArgb(7, 8, 15),
        Grid = Color.FromArgb(13, 20, 34),
        Line = Color.FromArgb(30, 52, 76),
        Primary = Color.FromArgb(0, 240, 255),
        Secondary = Color.FromArgb(255, 42, 109),
        Accent = Color.FromArgb(252, 238, 10),
        Alert = Color.FromArgb(255, 42, 109),
        Banner = Color.FromArgb(255, 42, 109),
        Text = Color.FromArgb(228, 251, 255),
        Dim = Color.FromArgb(92, 132, 165),
        NameOpacity = 185 / 255f,
    };

    /// <summary>
    /// Red, green and near-black: Capri's own colours (hair, accents, body) from
    /// github.com/lachydotmcg/capri-desktop, app/ArtColors.cs.
    /// </summary>
    public static readonly Theme Capri = new()
    {
        Name = "capri",
        DisplayName = "Capri",
        Background = ColorTranslator.FromHtml("#05030A"),
        Grid = Color.FromArgb(18, 10, 16),
        Line = Color.FromArgb(78, 10, 34),
        Primary = ColorTranslator.FromHtml("#FF0046"),
        Secondary = ColorTranslator.FromHtml("#00E86E"),
        Accent = ColorTranslator.FromHtml("#00E86E"),
        Alert = ColorTranslator.FromHtml("#FF0046"),
        Banner = ColorTranslator.FromHtml("#FF0046"),
        Text = ColorTranslator.FromHtml("#00E86E"),
        Dim = Color.FromArgb(140, 128, 136),
    };

    /// <summary>Every built-in theme, in tray-menu order. Add new themes here.</summary>
    public static IReadOnlyList<Theme> All { get; } = new[] { Crimson, Neon, Capri };

    public static Theme Default => Crimson;

    /// <summary>The theme with this name, or the default if the name is unknown or empty.</summary>
    public static Theme Find(string? name) =>
        All.FirstOrDefault(t => string.Equals(t.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Default;

    private static readonly Lazy<string> heading = new(() => PickFont("Bahnschrift SemiBold Condensed", "Bahnschrift", "Segoe UI"));
    private static readonly Lazy<string> mono = new(() => PickFont("Cascadia Mono", "Consolas", "Courier New"));

    /// <summary>Condensed sans for titles and adapter names (ships with Windows 10 1709+).</summary>
    public static string HeadingFamily => heading.Value;

    /// <summary>Monospace for addresses and data readouts.</summary>
    public static string MonoFamily => mono.Value;

    private static string PickFont(params string[] names)
    {
        using var installed = new InstalledFontCollection();
        var available = installed.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.FirstOrDefault(available.Contains) ?? names[^1];
    }
}
