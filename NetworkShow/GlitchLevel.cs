namespace NetworkShow;

/// <summary>How often and how hard the widget glitches on its own (the Glitch setting).</summary>
internal sealed record GlitchLevel(
    string Name,
    string DisplayName,
    bool Bursts,
    int MinGapMs,
    int MaxGapMs,
    int MinBurstMs,
    int MaxBurstMs,
    int MinBlipGapMs,
    int MaxBlipGapMs,
    int MinRgb,
    int MaxRgb,
    double MinScramble,
    double MaxScramble,
    int MaxSlices,
    int ShiftDivisor,
    double FlickerChance,
    int MaxBlocks)
{
    /// <summary>No glitches on their own; still a short one when an address changes or is copied.</summary>
    public static readonly GlitchLevel Off = new("off", "Off", false, 0, 0, 0, 0, 0, 0, 2, 6, 0.06, 0.18, 4, 20, 0.12, 0);

    /// <summary>The original behaviour: an occasional burst every 5–14 s.</summary>
    public static readonly GlitchLevel Low = new("low", "Low", true, 5_000, 14_000, 160, 520, 0, 0, 2, 6, 0.06, 0.18, 4, 20, 0.12, 0);

    public static readonly GlitchLevel Medium = new("medium", "Medium", true, 2_500, 7_000, 200, 700, 3_000, 7_000, 2, 8, 0.08, 0.24, 6, 15, 0.15, 3);

    /// <summary>Default: bursts every 1–4 s, single-frame blips in between, heavier tearing and pixel-noise blocks.</summary>
    public static readonly GlitchLevel High = new("high", "High", true, 1_000, 4_000, 250, 900, 400, 1_500, 3, 11, 0.10, 0.32, 8, 11, 0.20, 7);

    public static readonly GlitchLevel[] All = { Off, Low, Medium, High };

    public static GlitchLevel Default => High;

    public static GlitchLevel Find(string? name) =>
        All.FirstOrDefault(l => string.Equals(l.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Default;
}
