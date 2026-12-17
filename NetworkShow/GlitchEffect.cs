namespace NetworkShow;

/// <summary>A horizontal band of the frame drawn shifted sideways during a glitch.</summary>
internal readonly record struct GlitchSlice(int Y, int Height, int OffsetX, SliceTint Tint);

/// <summary>Which theme colour, if any, washes over a glitch slice.</summary>
internal enum SliceTint
{
    None,
    Primary,
    Secondary,
}

/// <summary>
/// Schedules short glitch bursts at random intervals and, while one is running,
/// produces fresh distortion values every frame.
/// </summary>
internal sealed class GlitchEffect
{
    private const string Glyphs = "!<>-_\\/[]{}=+*^?#%&$@01";

    private readonly Random rng = new();
    private readonly List<GlitchSlice> slices = new();
    private long burstEndMs;
    private long nextBurstMs;

    public GlitchEffect(long nowMs)
    {
        nextBurstMs = nowMs + rng.Next(2_500, 6_000);
    }

    public bool Active { get; private set; }

    /// <summary>Extra channel split (secondary left, primary right), in unscaled pixels.</summary>
    public int RgbShift { get; private set; }

    /// <summary>Chance that a character is swapped for a random glyph this frame.</summary>
    public double ScrambleChance { get; private set; }

    /// <summary>True on frames where the whole widget dims, like a failing display.</summary>
    public bool Flicker { get; private set; }

    public IReadOnlyList<GlitchSlice> Slices => slices;

    /// <summary>Starts (or extends) a burst now, e.g. when the addresses change.</summary>
    public void Trigger(long nowMs, int durationMs = 420)
    {
        burstEndMs = Math.Max(burstEndMs, nowMs + durationMs);
    }

    public void Update(long nowMs, int width, int height)
    {
        if (nowMs >= nextBurstMs)
        {
            Trigger(nowMs, rng.Next(160, 520));
            nextBurstMs = nowMs + rng.Next(5_000, 14_000);
        }

        Active = nowMs < burstEndMs;
        slices.Clear();
        RgbShift = 0;
        ScrambleChance = 0;
        Flicker = false;

        // Some frames inside a burst stay clean so it stutters instead of shaking smoothly.
        if (!Active || rng.NextDouble() < 0.25)
        {
            return;
        }

        RgbShift = rng.Next(2, 7);
        ScrambleChance = 0.06 + rng.NextDouble() * 0.12;
        Flicker = rng.NextDouble() < 0.12;

        int count = rng.Next(1, 5);
        int maxShift = Math.Max(8, width / 20);
        for (int i = 0; i < count; i++)
        {
            int h = rng.Next(3, Math.Max(4, height / 7));
            int y = rng.Next(0, Math.Max(1, height - h));
            int dx = rng.Next(-maxShift, maxShift + 1);
            var tint = rng.NextDouble() switch
            {
                < 0.25 => SliceTint.Secondary,
                < 0.45 => SliceTint.Primary,
                _ => SliceTint.None,
            };
            slices.Add(new GlitchSlice(y, h, dx, tint));
        }
    }

    /// <summary>Randomly corrupts characters while a burst is active; returns the text unchanged otherwise.</summary>
    public string Scramble(string text)
    {
        if (ScrambleChance <= 0)
        {
            return text;
        }

        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (!char.IsWhiteSpace(chars[i]) && rng.NextDouble() < ScrambleChance)
            {
                chars[i] = Glyphs[rng.Next(Glyphs.Length)];
            }
        }

        return new string(chars);
    }
}
