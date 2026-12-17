using System.Text.Json;

namespace NetworkShow;

/// <summary>
/// Per-user state kept in %LOCALAPPDATA%\NetworkShow\settings.json. The file is meant to be
/// hand-editable: indented, keys case-insensitive, comments and trailing commas accepted.
/// </summary>
internal sealed class WidgetSettings
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Visible { get; set; } = true;

    /// <summary>Name of the theme to use; one of <see cref="AvailableThemes"/>. Unknown names use the default.</summary>
    public string Theme { get; set; } = NetworkShow.Theme.Default.Name;

    /// <summary>"on" (default) or "off"; "auto" follows the Windows animation-effects setting.</summary>
    public string Animations { get; set; } = AnimationModes.Default.ToName();

    /// <summary>Written to the file so whoever edits it can see the choices; ignored when reading.</summary>
    public string[] AvailableThemes => NetworkShow.Theme.All.Select(t => t.Name).ToArray();

    /// <summary>Written to the file so whoever edits it can see the choices; ignored when reading.</summary>
    public string[] AvailableAnimations => AnimationModes.Names;

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetworkShow",
        "settings.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Loads the file, or returns defaults if it is missing or unreadable.</summary>
    public static WidgetSettings Load() => TryLoad(out var settings) ? settings : new WidgetSettings();

    /// <summary>
    /// Loads the file. Returns false if it exists but can't be read or parsed (for example while
    /// an editor is still writing it), so callers can keep what they have instead of resetting.
    /// </summary>
    public static bool TryLoad(out WidgetSettings settings)
    {
        settings = new WidgetSettings();
        try
        {
            if (!File.Exists(FilePath))
            {
                return true;
            }

            settings = JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(FilePath), Options) ?? new WidgetSettings();
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing the saved position is not worth crashing the widget.
        }
    }
}
