using System.Globalization;

namespace NetworkShow;

/// <summary>
/// A theme written by the user in settings.json under "CustomThemes". Every colour is optional:
/// anything left out (or unreadable) comes from the <see cref="Base"/> theme. Colours are
/// "#RRGGBB", "#AARRGGBB" or a colour name such as "teal".
/// </summary>
internal sealed class CustomTheme
{
    public string? Name { get; set; }
    public string? DisplayName { get; set; }

    /// <summary>Built-in theme to start from; defaults to the default theme.</summary>
    public string? Base { get; set; }

    public string? Title { get; set; }
    public string? Background { get; set; }
    public string? Grid { get; set; }
    public string? Line { get; set; }
    public string? Primary { get; set; }
    public string? Secondary { get; set; }
    public string? Accent { get; set; }
    public string? Alert { get; set; }
    public string? Banner { get; set; }
    public string? Text { get; set; }
    public string? Dim { get; set; }

    /// <summary>Opacity of adapter names, 0–1.</summary>
    public float? NameOpacity { get; set; }

    /// <summary>Built-in themes followed by the valid custom ones, in tray-menu order.</summary>
    public static IReadOnlyList<Theme> Catalog(IEnumerable<CustomTheme>? customs)
    {
        var list = new List<Theme>(Theme.All);
        foreach (var custom in customs ?? Enumerable.Empty<CustomTheme>())
        {
            // A custom theme needs a name that no other theme already uses.
            if (string.IsNullOrWhiteSpace(custom.Name)
                || list.Any(t => string.Equals(t.Name, custom.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            list.Add(custom.ToTheme());
        }

        return list;
    }

    /// <summary>The theme with this name from a catalog, or the default if it isn't there.</summary>
    public static Theme Find(IReadOnlyList<Theme> catalog, string? name) =>
        catalog.FirstOrDefault(t => string.Equals(t.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Theme.Default;

    private Theme ToTheme()
    {
        var b = Theme.Find(Base);
        string name = Name!.Trim();
        return b with
        {
            Name = name,
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? name : DisplayName.Trim(),
            Title = string.IsNullOrWhiteSpace(Title) ? b.Title : Title,
            Background = Opaque(Parse(Background) ?? b.Background),
            Grid = Parse(Grid) ?? b.Grid,
            Line = Parse(Line) ?? b.Line,
            Primary = Parse(Primary) ?? b.Primary,
            Secondary = Parse(Secondary) ?? b.Secondary,
            Accent = Parse(Accent) ?? b.Accent,
            Alert = Parse(Alert) ?? b.Alert,
            Banner = Parse(Banner) ?? b.Banner,
            Text = Parse(Text) ?? b.Text,
            Dim = Parse(Dim) ?? b.Dim,
            NameOpacity = NameOpacity is float o ? Math.Clamp(o, 0f, 1f) : b.NameOpacity,
        };
    }

    // The window background can't be see-through; the frame would smear over what's behind it.
    private static Color Opaque(Color c) => Color.FromArgb(255, c);

    private static Color? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string v = value.Trim();
        if (v.StartsWith('#') && (v.Length == 7 || v.Length == 9)
            && uint.TryParse(v.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex))
        {
            return v.Length == 7 ? Color.FromArgb(255, Color.FromArgb((int)hex)) : Color.FromArgb((int)hex);
        }

        var named = Color.FromName(v);
        return named.IsKnownColor ? Color.FromArgb(named.A, named.R, named.G, named.B) : null;
    }
}
