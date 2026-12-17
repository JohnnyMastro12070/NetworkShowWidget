using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NetworkShow;

/// <summary>
/// Draws the widget: a cached static layer (background grid, neon frame, accents), the live
/// text on top, then scanlines. Glitch slices are applied afterwards in <see cref="Present"/>.
/// All layout numbers are in 96-DPI pixels and multiplied by the scale.
/// </summary>
internal sealed class CyberRenderer : IDisposable
{
    private const string Title = "NETWORK//SHOW";
    private const int BaseWidth = 500;
    private const float Margin = 24;
    private const float HeaderY = 12;
    private const float HeaderRuleY = 44;
    private const float BannerY = 52;
    private const float BannerLineHeight = 13;
    private const float SectionY = 102;
    private const float RowsY = 120;
    private const float RowHeight = 36;
    private const float FooterGap = 8;
    private const float FooterHeight = 30;
    private const float CornerCut = 16;

    private static readonly string[] Banner =
    {
        "      ___ __________________  ___  __       ",
        "|\\ | |__   | ____________ |  |__  /  ` |__| ",
        "| \\| |___  | ____________ |  |___ \\__, |  | ",
    };

    private sealed class Row
    {
        public required string Name { get; init; }
        public DecodeText Ip { get; } = new();
    }

    private readonly float scale;
    private readonly Font titleFont;
    private readonly Font nameFont;
    private readonly Font bannerFont;
    private readonly Font labelFont;
    private readonly Font indexFont;
    private readonly Font ipFont;
    private readonly StringFormat ellipsis = new(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
    private readonly Random rng = new();
    private readonly List<Row> rows = new();

    private DateTime lastUpdated;
    private string? error;
    private Bitmap? staticLayer;
    private Bitmap? scanlines;

    // Fully composed calm frames (blink off / on), reused until the data changes.
    private readonly Bitmap?[] calmFrames = new Bitmap?[2];
    private readonly int[] calmVersions = { -1, -1 };
    private int dataVersion;

    public CyberRenderer(float scale)
    {
        this.scale = scale;
        titleFont = new Font(Theme.HeadingFamily, Px(26), FontStyle.Regular, GraphicsUnit.Pixel);
        nameFont = new Font(Theme.HeadingFamily, Px(15), FontStyle.Regular, GraphicsUnit.Pixel);
        bannerFont = new Font(Theme.MonoFamily, Px(12), FontStyle.Regular, GraphicsUnit.Pixel);
        labelFont = new Font(Theme.MonoFamily, Px(10.5f), FontStyle.Regular, GraphicsUnit.Pixel);
        indexFont = new Font(Theme.MonoFamily, Px(11), FontStyle.Bold, GraphicsUnit.Pixel);
        ipFont = new Font(Theme.MonoFamily, Px(19), FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private int RowCount => Math.Max(1, rows.Count);

    public Size Size => new(S(BaseWidth), S(RowsY + RowCount * RowHeight + FooterGap + FooterHeight));

    /// <summary>Takes a new reading. Returns true if anything differs from the previous one.</summary>
    public bool SetData(IReadOnlyList<AdapterAddress> addresses, string? newError, long nowMs, bool animate)
    {
        bool changed = newError != error
            || addresses.Count != rows.Count
            || addresses.Where((a, i) => rows[i].Name != a.AdapterName || rows[i].Ip.Target != a.Address).Any();

        error = newError;
        lastUpdated = DateTime.Now;
        dataVersion++;

        // Keep unchanged rows (and their finished decode) so only new values animate.
        var previous = rows.ToList();
        rows.Clear();
        foreach (var address in addresses)
        {
            var row = previous.FirstOrDefault(r => r.Name == address.AdapterName && r.Ip.Target == address.Address)
                ?? new Row { Name = address.AdapterName };
            previous.Remove(row);
            row.Ip.Set(address.Address, nowMs, animate);
            rows.Add(row);
        }

        return changed;
    }

    public static bool IsBlinkOn(long nowMs, bool animate) => !animate || nowMs % 1000 < 650;

    public bool IsDecoding(long nowMs) => rows.Any(r => !r.Ip.IsDone(nowMs));

    /// <summary>The window outline: top-left and bottom-right corners cut at 45°.</summary>
    public Region CreateShape(Size size)
    {
        using var path = FramePath(0, 0, size.Width, size.Height);
        return new Region(path);
    }

    /// <summary>
    /// Draws one frame. Glitch and decode frames are drawn live; calm frames reuse a cached
    /// composition (one per blink state) so idle animation costs one copy plus the scan beam.
    /// </summary>
    public void Render(Graphics g, Size size, long nowMs, GlitchEffect glitch, bool animate)
    {
        EnsureLayers(size);
        bool blinkOn = IsBlinkOn(nowMs, animate);

        if (glitch.Active || (animate && IsDecoding(nowMs)))
        {
            DrawScene(g, size, nowMs, glitch, animate, blinkOn);
        }
        else
        {
            int k = blinkOn ? 1 : 0;
            if (calmFrames[k] is not { } cached || cached.Size != size || calmVersions[k] != dataVersion)
            {
                calmFrames[k]?.Dispose();
                cached = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var cg = Graphics.FromImage(cached))
                {
                    DrawScene(cg, size, nowMs, glitch, animate: false, blinkOn);
                }

                calmFrames[k] = cached;
                calmVersions[k] = dataVersion;
            }

            g.DrawImageUnscaled(cached, 0, 0);
        }

        if (animate)
        {
            g.SmoothingMode = SmoothingMode.None;
            DrawScanBeam(g, size, nowMs);
        }
    }

    private void DrawScene(Graphics g, Size size, long nowMs, GlitchEffect glitch, bool animate, bool blinkOn)
    {
        g.DrawImageUnscaled(staticLayer!, 0, 0);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float alpha = glitch.Flicker ? 0.5f : 1f;
        int shift = glitch.RgbShift;
        float right = size.Width - Px(Margin);

        // Header: title with a permanent slight channel split, plus status light.
        DrawChromatic(g, glitch.Scramble(Title), titleFont, Theme.Cyan, Px(Margin), Px(HeaderY), 1 + shift, alpha);

        bool online = error is null && rows.Count > 0;
        string status = error is not null ? "ERROR" : online ? "ONLINE" : "NO LINK";
        Color statusColor = online ? Theme.Yellow : Theme.Magenta;
        float statusWidth = g.MeasureString(status, labelFont).Width;
        float statusX = right - statusWidth;
        float statusY = Px(HeaderY + 10);
        DrawText(g, glitch.Scramble(status), labelFont, statusColor, statusX, statusY, alpha);
        if (blinkOn)
        {
            using var dot = new SolidBrush(Fade(statusColor, alpha));
            float d = Px(7);
            g.FillEllipse(dot, statusX - d - Px(6), statusY + Px(3), d, d);
        }

        // Company banner in magenta with a cyan ghost.
        for (int i = 0; i < Banner.Length; i++)
        {
            DrawChromatic(g, glitch.Scramble(Banner[i]), bannerFont, Theme.Magenta, Px(Margin), Px(BannerY + i * BannerLineHeight), 1 + shift / 2, alpha);
        }

        // Section label: "// IPv4 INTERFACES ──────── [03]"
        string label = "// IPV4 INTERFACES";
        string count = $"[{rows.Count:00}]";
        float labelWidth = g.MeasureString(label, labelFont).Width;
        float countWidth = g.MeasureString(count, labelFont).Width;
        DrawText(g, glitch.Scramble(label), labelFont, Theme.Dim, Px(Margin), Px(SectionY), alpha);
        DrawText(g, count, labelFont, Theme.Yellow, right - countWidth, Px(SectionY), alpha);
        using (var rule = new Pen(Theme.Line, Px(1)))
        {
            float ruleY = Px(SectionY + 7);
            g.DrawLine(rule, Px(Margin) + labelWidth + Px(4), ruleY, right - countWidth - Px(6), ruleY);
        }

        DrawRows(g, size, nowMs, glitch, animate, alpha, shift);

        // Footer.
        float footerY = Px(RowsY + RowCount * RowHeight + FooterGap);
        using (var rule = new Pen(Theme.Line, Px(1)))
        {
            g.DrawLine(rule, Px(20), footerY, size.Width - Px(20), footerY);
        }

        DrawText(g, $"SYNC {lastUpdated:yyyy-MM-dd HH:mm:ss}", labelFont, Theme.Dim, Px(Margin), footerY + Px(8), alpha);
        string tag = "SYS.NET//MONITOR";
        float tagWidth = g.MeasureString(tag, labelFont).Width;
        float cursorWidth = Px(7);
        DrawText(g, glitch.Scramble(tag), labelFont, Theme.Dim, right - tagWidth - cursorWidth - Px(4), footerY + Px(8), alpha);
        if (blinkOn)
        {
            using var cursor = new SolidBrush(Fade(Theme.Cyan, alpha));
            g.FillRectangle(cursor, right - cursorWidth, footerY + Px(10), cursorWidth, Px(11));
        }

        g.DrawImageUnscaled(scanlines!, 0, 0);
    }

    /// <summary>Copies the rendered frame to the screen, tearing it into shifted bands while a glitch runs.</summary>
    public static void Present(Graphics g, Bitmap frame, GlitchEffect glitch)
    {
        g.DrawImageUnscaled(frame, 0, 0);
        foreach (var slice in glitch.Slices)
        {
            var source = new Rectangle(0, slice.Y, frame.Width, slice.Height);
            var target = new Rectangle(slice.OffsetX, slice.Y, frame.Width, slice.Height);
            g.DrawImage(frame, target, source, GraphicsUnit.Pixel);
            if (slice.Tint is Color tint)
            {
                using var brush = new SolidBrush(tint);
                g.FillRectangle(brush, target);
            }
        }
    }

    private void DrawRows(Graphics g, Size size, long nowMs, GlitchEffect glitch, bool animate, float alpha, int shift)
    {
        float right = size.Width - Px(Margin);

        if (rows.Count == 0)
        {
            string message = error ?? "NO ACTIVE INTERFACES DETECTED";
            DrawChromatic(g, glitch.Scramble(message.ToUpperInvariant()), nameFont, Theme.Magenta, Px(Margin), Px(RowsY + 9), shift, alpha);
            return;
        }

        using var separator = new Pen(Theme.Line, Px(1)) { DashPattern = new[] { 2f, 3f } };
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            float top = Px(RowsY + i * RowHeight);

            DrawText(g, $"{i + 1:00}", indexFont, Theme.Yellow, Px(Margin), top + Px(11), alpha);

            string ip = animate ? row.Ip.Current(nowMs, rng) : row.Ip.Target;
            float ipWidth = g.MeasureString(ip, ipFont).Width;
            float ipX = right - ipWidth;
            float ipY = top + Px(6);

            // Neon glow: a faint halo of offset copies under the address.
            using (var glow = new SolidBrush(Color.FromArgb((int)(55 * alpha), Theme.Cyan)))
            {
                float o = Px(1.5f);
                g.DrawString(ip, ipFont, glow, ipX - o, ipY);
                g.DrawString(ip, ipFont, glow, ipX + o, ipY);
                g.DrawString(ip, ipFont, glow, ipX, ipY - o);
                g.DrawString(ip, ipFont, glow, ipX, ipY + o);
            }

            DrawChromatic(g, ip, ipFont, Theme.Text, ipX, ipY, shift, alpha);

            float nameX = Px(Margin + 28);
            var nameBox = new RectangleF(nameX, top + Px(9), Math.Max(0, ipX - nameX - Px(12)), Px(22));
            using (var nameBrush = new SolidBrush(Color.FromArgb((int)(185 * alpha), Theme.Cyan)))
            {
                g.DrawString(glitch.Scramble(row.Name.ToUpperInvariant()), nameFont, nameBrush, nameBox, ellipsis);
            }

            if (i < rows.Count - 1)
            {
                float y = top + Px(RowHeight) - Px(1);
                g.DrawLine(separator, Px(Margin), y, right, y);
            }
        }
    }

    /// <summary>The area the scan beam covers at a moment, so calm frames can repaint just that strip.</summary>
    public Rectangle BeamBounds(Size size, long nowMs)
    {
        var band = BeamBand(size, nowMs);
        return Rectangle.Inflate(Rectangle.Round(band), 0, 2);
    }

    private RectangleF BeamBand(Size size, long nowMs)
    {
        const int periodMs = 4200;
        float bandHeight = Px(46);
        float y = (nowMs % periodMs) / (float)periodMs * (size.Height + bandHeight) - bandHeight;
        return new RectangleF(0, y, size.Width, bandHeight);
    }

    private void DrawScanBeam(Graphics g, Size size, long nowMs)
    {
        var band = BeamBand(size, nowMs);
        using var brush = new LinearGradientBrush(band, Color.Transparent, Color.Transparent, LinearGradientMode.Vertical)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(0, Theme.Cyan), Color.FromArgb(22, Theme.Cyan), Color.FromArgb(0, Theme.Cyan) },
                Positions = new[] { 0f, 0.8f, 1f },
            },
        };
        g.FillRectangle(brush, band);
    }

    private void DrawChromatic(Graphics g, string text, Font font, Color color, float x, float y, int shift, float alpha)
    {
        if (shift > 0)
        {
            float o = Px(shift);
            using var red = new SolidBrush(Color.FromArgb((int)(150 * alpha), Theme.Magenta));
            using var blue = new SolidBrush(Color.FromArgb((int)(150 * alpha), Theme.Cyan));
            g.DrawString(text, font, red, x - o, y);
            g.DrawString(text, font, blue, x + o, y);
        }

        DrawText(g, text, font, color, x, y, alpha);
    }

    private static void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float alpha)
    {
        using var brush = new SolidBrush(Fade(color, alpha));
        g.DrawString(text, font, brush, x, y);
    }

    private static Color Fade(Color color, float alpha) => Color.FromArgb((int)(color.A * alpha), color);

    private void EnsureLayers(Size size)
    {
        if (staticLayer is not null && staticLayer.Size == size)
        {
            return;
        }

        staticLayer?.Dispose();
        scanlines?.Dispose();
        dataVersion++;
        staticLayer = BuildStaticLayer(size);
        scanlines = BuildScanlines(size);
    }

    private Bitmap BuildStaticLayer(Size size)
    {
        var bitmap = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Theme.Background);

        using (var grid = new Pen(Theme.Grid, 1))
        {
            int step = S(18);
            for (int x = step; x < size.Width; x += step)
            {
                g.DrawLine(grid, x, 0, x, size.Height);
            }

            for (int y = step; y < size.Height; y += step)
            {
                g.DrawLine(grid, 0, y, size.Width, y);
            }
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = size.Width;
        float h = size.Height;
        float cut = Px(CornerCut);

        // Header rule with a bright cyan lead-in.
        using (var rule = new Pen(Theme.Line, Px(1)))
        {
            g.DrawLine(rule, Px(20), Px(HeaderRuleY), w - Px(20), Px(HeaderRuleY));
        }

        using (var lead = new Pen(Theme.Cyan, Px(2)))
        {
            g.DrawLine(lead, Px(20), Px(HeaderRuleY), Px(84), Px(HeaderRuleY));
        }

        // Neon frame.
        float half = Px(1.5f) / 2;
        using (var path = FramePath(half, half, w - half, h - half))
        using (var frame = new Pen(Color.FromArgb(210, Theme.Cyan), Px(1.5f)))
        {
            g.DrawPath(frame, path);
        }

        // Accents: thick cyan on the top-left cut, magenta bar top-right, yellow bar bottom-left.
        using (var accent = new Pen(Theme.Cyan, Px(3)))
        {
            g.DrawLine(accent, 0, cut + Px(2), cut + Px(2), 0);
        }

        using (var magenta = new SolidBrush(Theme.Magenta))
        {
            g.FillRectangle(magenta, w - Px(160), 0, Px(96), Px(3));
            g.FillRectangle(magenta, w - Px(56), 0, Px(12), Px(3));
        }

        using (var yellow = new SolidBrush(Theme.Yellow))
        {
            g.FillRectangle(yellow, 0, h - Px(3), Px(72), Px(3));
        }

        // Tick marks down the right edge.
        using (var tick = new Pen(Color.FromArgb(140, Theme.Dim), Px(1)))
        {
            for (float y = Px(56); y < Px(96); y += Px(6))
            {
                g.DrawLine(tick, w - Px(8), y, w - Px(4), y);
            }
        }

        return bitmap;
    }

    private Bitmap BuildScanlines(Size size)
    {
        var bitmap = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        using var pen = new Pen(Color.FromArgb(60, 0, 0, 0), 1);
        int step = Math.Max(2, S(3));
        for (int y = 0; y < size.Height; y += step)
        {
            g.DrawLine(pen, 0, y, size.Width, y);
        }

        return bitmap;
    }

    private GraphicsPath FramePath(float left, float top, float right, float bottom)
    {
        float cut = Px(CornerCut);
        var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(left + cut, top),
            new PointF(right, top),
            new PointF(right, bottom - cut),
            new PointF(right - cut, bottom),
            new PointF(left, bottom),
            new PointF(left, top + cut),
        });
        return path;
    }

    private float Px(float value) => value * scale;

    private int S(float value) => (int)Math.Round(value * scale);

    public void Dispose()
    {
        titleFont.Dispose();
        nameFont.Dispose();
        bannerFont.Dispose();
        labelFont.Dispose();
        indexFont.Dispose();
        ipFont.Dispose();
        ellipsis.Dispose();
        staticLayer?.Dispose();
        scanlines?.Dispose();
        calmFrames[0]?.Dispose();
        calmFrames[1]?.Dispose();
    }
}
