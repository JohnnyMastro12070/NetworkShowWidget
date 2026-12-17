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

/// <summary>A small rectangle of solid "pixel noise" drawn over the frame during a glitch.</summary>
internal readonly record struct GlitchBlock(Rectangle Bounds, SliceTint Tint);

/// <summary>
/// Schedules short glitch bursts at random intervals and, while one is running,
/// produces fresh distortion values every frame.
/// </summary>
internal sealed class GlitchEffect
{
    private const string Glyphs = "!<>-_\\/[]{}=+*^?#%&$@01";

    private readonly Random rng = new();
    private readonly List<GlitchSlice> slices = new();
    private readonly List<GlitchBlock> blocks = new();
    private GlitchLevel level;
    private long burstEndMs;
    private long nextBurstMs;
    private long nextBlipMs;

    public GlitchEffect(long nowMs, GlitchLevel level)
    {
        this.level = level;
        Schedule(nowMs, first: true);
    }

    /// <summary>Changes how often and how hard bursts come; takes effect from now.</summary>
    public void SetLevel(GlitchLevel newLevel, long nowMs)
    {
        level = newLevel;
        Schedule(nowMs, first: true);
    }

    private void Schedule(long nowMs, bool first)
    {
        nextBurstMs = !level.Bursts ? long.MaxValue
            : first ? nowMs + rng.Next(Math.Min(2_500, level.MinGapMs), Math.Min(6_000, level.MaxGapMs) + 1)
            : nowMs + rng.Next(level.MinGapMs, level.MaxGapMs + 1);
        nextBlipMs = level.MaxBlipGapMs > 0 ? nowMs + rng.Next(level.MinBlipGapMs, level.MaxBlipGapMs + 1) : long.MaxValue;
    }

    public bool Active { get; private set; }

    /// <summary>Extra channel split (secondary left, primary right), in unscaled pixels.</summary>
    public int RgbShift { get; private set; }

    /// <summary>Chance that a character is swapped for a random glyph this frame.</summary>
    public double ScrambleChance { get; private set; }

    /// <summary>True on frames where the whole widget dims, like a failing display.</summary>
    public bool Flicker { get; private set; }

    public IReadOnlyList<GlitchSlice> Slices => slices;

    public IReadOnlyList<GlitchBlock> Blocks => blocks;

    /// <summary>Starts (or extends) a burst now, e.g. when the addresses change.</summary>
    public void Trigger(long nowMs, int durationMs = 420)
    {
        burstEndMs = Math.Max(burstEndMs, nowMs + durationMs);
    }

    public void Update(long nowMs, int width, int height)
    {
        if (nowMs >= nextBurstMs)
        {
            Trigger(nowMs, rng.Next(level.MinBurstMs, level.MaxBurstMs + 1));
            nextBurstMs = nowMs + rng.Next(level.MinGapMs, level.MaxGapMs + 1);
        }

        // Blips: one or two broken frames between bursts, so the screen never looks fully stable.
        if (nowMs >= nextBlipMs)
        {
            Trigger(nowMs, rng.Next(35, 90));
            nextBlipMs = nowMs + rng.Next(level.MinBlipGapMs, level.MaxBlipGapMs + 1);
        }

        Active = nowMs < burstEndMs;
        slices.Clear();
        blocks.Clear();
        RgbShift = 0;
        ScrambleChance = 0;
        Flicker = false;

        // Some frames inside a burst stay clean so it stutters instead of shaking smoothly.
        if (!Active || rng.NextDouble() < 0.25)
        {
            return;
        }

        RgbShift = rng.Next(level.MinRgb, level.MaxRgb + 1);
        ScrambleChance = level.MinScramble + rng.NextDouble() * (level.MaxScramble - level.MinScramble);
        Flicker = rng.NextDouble() < level.FlickerChance;

        int count = rng.Next(1, level.MaxSlices + 1);
        int maxShift = Math.Max(8, width / level.ShiftDivisor);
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

        int blockCount = level.MaxBlocks > 0 ? rng.Next(0, level.MaxBlocks + 1) : 0;
        for (int i = 0; i < blockCount; i++)
        {
            int w = rng.Next(4, Math.Max(5, width / 9));
            int h = rng.Next(2, Math.Max(3, height / 22));
            var bounds = new Rectangle(rng.Next(0, Math.Max(1, width - w)), rng.Next(0, Math.Max(1, height - h)), w, h);
            blocks.Add(new GlitchBlock(bounds, rng.NextDouble() < 0.5 ? SliceTint.Primary : SliceTint.Secondary));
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
