namespace NetworkShow;

/// <summary>
/// "Decrypting" text reveal: characters cycle through random hex digits and lock in
/// one by one from left to right. Dots and spaces stay put so an IP keeps its shape.
/// </summary>
internal sealed class DecodeText
{
    private const string Noise = "0123456789ABCDEF";
    private const int StartDelayMs = 120;
    private const int PerCharMs = 45;

    private long startMs = long.MinValue / 2;

    public string Target { get; private set; } = "";

    public void Set(string value, long nowMs, bool animate)
    {
        if (value == Target)
        {
            return;
        }

        Target = value;
        startMs = animate ? nowMs : long.MinValue / 2;
    }

    public bool IsDone(long nowMs) => nowMs - startMs >= StartDelayMs + Target.Length * PerCharMs;

    public string Current(long nowMs, Random rng)
    {
        if (IsDone(nowMs))
        {
            return Target;
        }

        long elapsed = nowMs - startMs;
        var chars = Target.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            bool locked = elapsed >= StartDelayMs + i * PerCharMs;
            if (!locked && chars[i] != '.' && chars[i] != ' ')
            {
                chars[i] = Noise[rng.Next(Noise.Length)];
            }
        }

        return new string(chars);
    }
}
