namespace NetworkShow;

/// <summary>
/// Whether the widget animates (scan beam, blinking, decode, glitches). On is the default;
/// Auto follows Windows: Settings → Accessibility → Visual effects → Animation effects.
/// </summary>
internal enum AnimationMode
{
    Auto,
    On,
    Off,
}

internal static class AnimationModes
{
    /// <summary>The values accepted in settings.json, in tray-menu order.</summary>
    public static readonly string[] Names = { "auto", "on", "off" };

    public const AnimationMode Default = AnimationMode.On;

    /// <summary>Reads a settings.json value; missing or unrecognised means <see cref="Default"/>.</summary>
    public static AnimationMode Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "auto" => AnimationMode.Auto,
        "on" or "true" => AnimationMode.On,
        "off" or "false" => AnimationMode.Off,
        _ => Default,
    };

    public static string ToName(this AnimationMode mode) => mode.ToString().ToLowerInvariant();
}
