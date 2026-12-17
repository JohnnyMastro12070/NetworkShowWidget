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
    private const int BaseWidth = 500;
    private const float Margin = 24;
    private const float BannerLineHeight = 13;
    private const float RowHeight = 52;
    public const int CopyFlashMs = 1400;
    private const float FooterGap = 8;
    private const float FooterHeight = 30;
    private const float CornerCut = 16;

    private static readonly string[] Banner =
    {
        "      ___ __________________  ___  __       ",
        "|\\ | |__   | ____________ |  |__  /  ` |__| ",
        "| \\| |___  | ____________ |  |___ \\__, |  | ",
    };

    /// <summary>Vertical positions of the header blocks; a theme with a title pushes the banner down.</summary>
    private readonly record struct Layout(float TitleY, float BannerY, float HeaderRuleY, float StatusY, float SectionY, float RowsY, float TicksY)
    {
        public static Layout For(Theme theme) => theme.Title is null
            ? new Layout(TitleY: 0, BannerY: 16, HeaderRuleY: 64, StatusY: 28, SectionY: 74, RowsY: 92, TicksY: 74)
            : new Layout(TitleY: 12, BannerY: 52, HeaderRuleY: 44, StatusY: 22, SectionY: 102, RowsY: 120, TicksY: 56);
    }

    private sealed class Row
    {
        public required string Name { get; init; }
        public required string AdapterId { get; init; }
        public bool IsPublic { get; init; }
        public DecodeText Ip { get; } = new();
    }

    private float scale;
    private Font titleFont = null!;
    private Font nameFont = null!;
    private Font bannerFont = null!;
    private Font labelFont = null!;
    private Font indexFont = null!;
    private Font ipFont = null!;
    private readonly StringFormat ellipsis = new(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
    private readonly Random rng = new();
    private readonly List<Row> rows = new();     // adapters
    private readonly List<Row> display = new();  // what is drawn: the public-IP row (if any), then adapters
    private Row? publicRow;

    private Theme theme;
    private Layout layout;
    private DateTime lastUpdated;
    private string? error;
    private TrafficMonitor? traffic;
    private ConnectionStatus? connection;
    private int copiedRow = -1;
    private Bitmap? staticLayer;
    private Bitmap? scanlines;

    // Fully composed calm frames (blink off / on), reused until the data changes.
    private readonly Bitmap?[] calmFrames = new Bitmap?[2];
    private readonly int[] calmVersions = { -1, -1 };
    private int dataVersion;

    public CyberRenderer(float scale, Theme theme)
    {
        this.scale = scale;
        this.theme = theme;
        layout = Layout.For(theme);
        CreateFonts();
    }

    /// <summary>Changes the overall size (DPI scale times the Size setting); everything is redrawn at the new scale.</summary>
    public void SetScale(float newScale)
    {
        if (newScale == scale)
        {
            return;
        }

        scale = newScale;
        DisposeFonts();
        CreateFonts();
        staticLayer?.Dispose();
        staticLayer = null;
        dataVersion++;
    }

    private void CreateFonts()
    {
        titleFont = new Font(Theme.HeadingFamily, Px(26), FontStyle.Regular, GraphicsUnit.Pixel);
        nameFont = new Font(Theme.HeadingFamily, Px(15), FontStyle.Regular, GraphicsUnit.Pixel);
        bannerFont = new Font(Theme.MonoFamily, Px(12), FontStyle.Regular, GraphicsUnit.Pixel);
        labelFont = new Font(Theme.MonoFamily, Px(10.5f), FontStyle.Regular, GraphicsUnit.Pixel);
        indexFont = new Font(Theme.MonoFamily, Px(11), FontStyle.Bold, GraphicsUnit.Pixel);
        ipFont = new Font(Theme.MonoFamily, Px(19), FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private int RowCount => Math.Max(1, display.Count);

    public Size Size => new(S(BaseWidth), S(layout.RowsY + RowCount * RowHeight + FooterGap + FooterHeight));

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
                ?? new Row { Name = address.AdapterName, AdapterId = address.AdapterId };
            previous.Remove(row);
            row.Ip.Set(address.Address, nowMs, animate);
            rows.Add(row);
        }

        RebuildDisplay();
        return changed;
    }

    /// <summary>Shows (or, with null, removes) the public-IP row above the adapters.</summary>
    public void SetPublicIp(string? address, long nowMs, bool animate)
    {
        if (address is null)
        {
            publicRow = null;
        }
        else if (publicRow is null || publicRow.Ip.Target != address)
        {
            publicRow = new Row { Name = "PUBLIC IP // WAN", AdapterId = "", IsPublic = true };
            publicRow.Ip.Set(address, nowMs, animate);
        }

        dataVersion++;
        RebuildDisplay();
    }

    private void RebuildDisplay()
    {
        display.Clear();
        if (rows.Count == 0)
        {
            return; // Without a link the "no interfaces" message stands alone.
        }

        if (publicRow is not null)
        {
            display.Add(publicRow);
        }

        display.AddRange(rows);
    }

    /// <summary>Where the per-adapter rates and sparklines come from.</summary>
    public void SetTraffic(TrafficMonitor monitor)
    {
        traffic = monitor;
        dataVersion++;
    }

    /// <summary>Call after each traffic sample so cached frames pick up the new numbers.</summary>
    public void TrafficUpdated() => dataVersion++;

    public void SetConnection(ConnectionStatus status)
    {
        if (connection != status)
        {
            connection = status;
            dataVersion++;
        }
    }

    /// <summary>Highlights a row with "COPIED" until <see cref="ClearCopied"/>.</summary>
    public void ShowCopied(int index)
    {
        copiedRow = index;
        dataVersion++;
    }

    public void ClearCopied()
    {
        if (copiedRow >= 0)
        {
            copiedRow = -1;
            dataVersion++;
        }
    }

    /// <summary>The row under a client point, or -1.</summary>
    public int RowAt(Point point, Size size)
    {
        if (point.X < Px(Margin) - Px(8) || point.X > size.Width - Px(Margin) + Px(8))
        {
            return -1;
        }

        for (int i = 0; i < display.Count; i++)
        {
            float top = Px(layout.RowsY + i * RowHeight);
            if (point.Y >= top && point.Y < top + Px(RowHeight))
            {
                return i;
            }
        }

        return -1;
    }

    public string? AddressAt(int index) => index >= 0 && index < display.Count ? display[index].Ip.Target : null;

    /// <summary>Switches colours (and layout, if the title changes); cached layers are rebuilt on the next frame.</summary>
    public void SetTheme(Theme newTheme)
    {
        theme = newTheme;
        layout = Layout.For(newTheme);
        staticLayer?.Dispose();
        staticLayer = null;
        dataVersion++;
    }

    public static bool IsBlinkOn(long nowMs, bool animate) => !animate || nowMs % 1000 < 650;

    public bool IsDecoding(long nowMs) => display.Any(r => !r.Ip.IsDone(nowMs));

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

        // Header: optional title, company banner, status light on the right.
        if (theme.Title is { } title)
        {
            DrawChromatic(g, glitch.Scramble(title), titleFont, theme.Primary, Px(Margin), Px(layout.TitleY), 1 + shift, alpha);
        }

        var (status, statusColor) = StatusText();
        float statusWidth = g.MeasureString(status, labelFont).Width;
        float statusX = right - statusWidth;
        float statusY = Px(layout.StatusY);
        DrawText(g, glitch.Scramble(status), labelFont, statusColor, statusX, statusY, alpha);
        if (blinkOn)
        {
            using var dot = new SolidBrush(Fade(statusColor, alpha));
            float d = Px(7);
            g.FillEllipse(dot, statusX - d - Px(6), statusY + Px(3), d, d);
        }

        // Company banner with a channel-split ghost.
        for (int i = 0; i < Banner.Length; i++)
        {
            DrawChromatic(g, glitch.Scramble(Banner[i]), bannerFont, theme.Banner, Px(Margin), Px(layout.BannerY + i * BannerLineHeight), 1 + shift / 2, alpha);
        }

        // Section label: "// IPv4 INTERFACES ──────── [03]"
        string label = "// IPV4 INTERFACES";
        string count = $"[{rows.Count:00}]";
        float labelWidth = g.MeasureString(label, labelFont).Width;
        float countWidth = g.MeasureString(count, labelFont).Width;
        DrawText(g, glitch.Scramble(label), labelFont, theme.Dim, Px(Margin), Px(layout.SectionY), alpha);
        DrawText(g, count, labelFont, theme.Accent, right - countWidth, Px(layout.SectionY), alpha);
        using (var rule = new Pen(theme.Line, Px(1)))
        {
            float ruleY = Px(layout.SectionY + 7);
            g.DrawLine(rule, Px(Margin) + labelWidth + Px(4), ruleY, right - countWidth - Px(6), ruleY);
        }

        DrawRows(g, size, nowMs, glitch, animate, alpha, shift);

        // Footer.
        float footerY = Px(layout.RowsY + RowCount * RowHeight + FooterGap);
        using (var rule = new Pen(theme.Line, Px(1)))
        {
            g.DrawLine(rule, Px(20), footerY, size.Width - Px(20), footerY);
        }

        DrawText(g, $"SYNC {lastUpdated:yyyy-MM-dd HH:mm:ss}", labelFont, theme.Dim, Px(Margin), footerY + Px(8), alpha);
        string tag = "SYS.NET//MONITOR";
        float tagWidth = g.MeasureString(tag, labelFont).Width;
        float cursorWidth = Px(7);
        DrawText(g, glitch.Scramble(tag), labelFont, theme.Dim, right - tagWidth - cursorWidth - Px(4), footerY + Px(8), alpha);
        if (blinkOn)
        {
            using var cursor = new SolidBrush(Fade(theme.Primary, alpha));
            g.FillRectangle(cursor, right - cursorWidth, footerY + Px(10), cursorWidth, Px(11));
        }

        g.DrawImageUnscaled(scanlines!, 0, 0);
    }

    /// <summary>Header status: link and internet state from Windows, plus the round trip to the router.</summary>
    private (string Text, Color Color) StatusText()
    {
        if (error is not null)
        {
            return ("ERROR", theme.Alert);
        }

        if (rows.Count == 0)
        {
            return ("NO LINK", theme.Alert);
        }

        return connection?.Internet switch
        {
            InternetState.LocalOnly => ("LOCAL ONLY", theme.Alert),
            InternetState.None => ("NO INTERNET", theme.Alert),
            _ => (connection?.GatewayMs is int ms ? $"ONLINE // GW {ms} MS" : "ONLINE", theme.Accent),
        };
    }

    /// <summary>Copies the rendered frame to the screen, tearing it into shifted bands while a glitch runs.</summary>
    public void Present(Graphics g, Bitmap frame, GlitchEffect glitch)
    {
        g.DrawImageUnscaled(frame, 0, 0);
        foreach (var slice in glitch.Slices)
        {
            var source = new Rectangle(0, slice.Y, frame.Width, slice.Height);
            var target = new Rectangle(slice.OffsetX, slice.Y, frame.Width, slice.Height);
            g.DrawImage(frame, target, source, GraphicsUnit.Pixel);
            Color? tint = slice.Tint switch
            {
                SliceTint.Secondary => Color.FromArgb(55, theme.Secondary),
                SliceTint.Primary => Color.FromArgb(45, theme.Primary),
                _ => null,
            };
            if (tint is { } color)
            {
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, target);
            }
        }

        foreach (var block in glitch.Blocks)
        {
            using var brush = new SolidBrush(Color.FromArgb(150, block.Tint == SliceTint.Primary ? theme.Primary : theme.Secondary));
            g.FillRectangle(brush, block.Bounds);
        }
    }

    private void DrawRows(Graphics g, Size size, long nowMs, GlitchEffect glitch, bool animate, float alpha, int shift)
    {
        float right = size.Width - Px(Margin);

        if (rows.Count == 0)
        {
            string message = error ?? "NO ACTIVE INTERFACES DETECTED";
            DrawChromatic(g, glitch.Scramble(message.ToUpperInvariant()), nameFont, theme.Alert, Px(Margin), Px(layout.RowsY + 9), shift, alpha);
            return;
        }

        using var separator = new Pen(theme.Line, Px(1)) { DashPattern = new[] { 2f, 3f } };
        int firstAdapter = publicRow is not null ? 1 : 0;
        for (int i = 0; i < display.Count; i++)
        {
            var row = display[i];
            float top = Px(layout.RowsY + i * RowHeight);
            bool copied = i == copiedRow;

            if (copied)
            {
                using var highlight = new SolidBrush(Fade(Color.FromArgb(28, theme.Accent), alpha));
                g.FillRectangle(highlight, Px(Margin) - Px(6), top + Px(1), right - Px(Margin) + Px(12), Px(RowHeight) - Px(3));
            }

            DrawText(g, row.IsPublic ? "WAN" : $"{i - firstAdapter + 1:00}", indexFont, theme.Accent, Px(Margin), top + Px(9), alpha);

            string ip = animate ? row.Ip.Current(nowMs, rng) : row.Ip.Target;
            float ipWidth = g.MeasureString(ip, ipFont).Width;
            float ipX = right - ipWidth;
            float ipY = top + Px(4);

            // Neon glow: a faint halo of offset copies under the address.
            using (var glow = new SolidBrush(Color.FromArgb((int)(55 * alpha), theme.Primary)))
            {
                float o = Px(1.5f);
                g.DrawString(ip, ipFont, glow, ipX - o, ipY);
                g.DrawString(ip, ipFont, glow, ipX + o, ipY);
                g.DrawString(ip, ipFont, glow, ipX, ipY - o);
                g.DrawString(ip, ipFont, glow, ipX, ipY + o);
            }

            DrawChromatic(g, ip, ipFont, theme.Text, ipX, ipY, shift, alpha);

            float nameX = Px(Margin + 28);
            var nameBox = new RectangleF(nameX, top + Px(7), Math.Max(0, ipX - nameX - Px(12)), Px(22));
            using (var nameBrush = new SolidBrush(Fade(theme.Primary, alpha * theme.NameOpacity)))
            {
                g.DrawString(glitch.Scramble(row.Name.ToUpperInvariant()), nameFont, nameBrush, nameBox, ellipsis);
            }

            // Second line: live rates on the left, a one-minute sparkline under the address.
            float lineY = top + Px(31);
            var rates = traffic?.Get(row.AdapterId);
            if (copied)
            {
                DrawText(g, ">> COPIED TO CLIPBOARD", labelFont, theme.Accent, nameX, lineY, alpha);
            }
            else if (row.IsPublic)
            {
                DrawText(g, "INTERNET-FACING ADDRESS", labelFont, theme.Dim, nameX, lineY, alpha);
            }
            else
            {
                string rx = $"RX {TrafficMonitor.FormatRate(rates?.DownRate ?? 0)}";
                string tx = $"TX {TrafficMonitor.FormatRate(rates?.UpRate ?? 0)}";
                DrawText(g, rx, labelFont, theme.Primary, nameX, lineY, alpha);
                DrawText(g, tx, labelFont, theme.Secondary, nameX + Px(112), lineY, alpha);
            }

            if (rates is not null)
            {
                DrawSparkline(g, rates, new RectangleF(right - Px(170), top + Px(30), Px(170), Px(15)), alpha);
            }

            if (i < display.Count - 1)
            {
                float y = top + Px(RowHeight) - Px(1);
                g.DrawLine(separator, Px(Margin), y, right, y);
            }
        }
    }

    /// <summary>Download as a filled area (primary), upload as a line (secondary), oldest on the left.</summary>
    private void DrawSparkline(Graphics g, AdapterTraffic rates, RectangleF box, float alpha)
    {
        using (var baseline = new Pen(Fade(theme.Line, alpha), Px(1)))
        {
            g.DrawLine(baseline, box.Left, box.Bottom, box.Right, box.Bottom);
        }

        int n = rates.Count;
        if (n < 2)
        {
            return;
        }

        int length = AdapterTraffic.HistoryLength;
        int start = length - n;
        float max = 4096; // so a near-idle link stays flat instead of magnifying noise
        for (int i = start; i < length; i++)
        {
            max = Math.Max(max, Math.Max(rates.Down[i], rates.Up[i]));
        }

        float step = box.Width / (length - 1);
        var down = new PointF[n];
        var up = new PointF[n];
        for (int k = 0; k < n; k++)
        {
            int i = start + k;
            float x = box.Left + i * step;
            down[k] = new PointF(x, box.Bottom - rates.Down[i] / max * box.Height);
            up[k] = new PointF(x, box.Bottom - rates.Up[i] / max * box.Height);
        }

        var area = new PointF[n + 2];
        down.CopyTo(area, 0);
        area[n] = new PointF(down[^1].X, box.Bottom);
        area[n + 1] = new PointF(down[0].X, box.Bottom);
        using (var fill = new SolidBrush(Fade(Color.FromArgb(50, theme.Primary), alpha)))
        {
            g.FillPolygon(fill, area);
        }

        using (var downPen = new Pen(Fade(theme.Primary, alpha), Px(1.2f)))
        {
            g.DrawLines(downPen, down);
        }

        using (var upPen = new Pen(Fade(theme.Secondary, alpha), Px(1.2f)))
        {
            g.DrawLines(upPen, up);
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
                Colors = new[] { Color.FromArgb(0, theme.Primary), Color.FromArgb(22, theme.Primary), Color.FromArgb(0, theme.Primary) },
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
            using var left = new SolidBrush(Color.FromArgb((int)(170 * alpha), theme.Secondary));
            using var rightGhost = new SolidBrush(Color.FromArgb((int)(150 * alpha), theme.Primary));
            g.DrawString(text, font, left, x - o, y);
            g.DrawString(text, font, rightGhost, x + o, y);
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
        g.Clear(theme.Background);

        using (var grid = new Pen(theme.Grid, 1))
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

        // Header rule with a bright lead-in.
        using (var rule = new Pen(theme.Line, Px(1)))
        {
            g.DrawLine(rule, Px(20), Px(layout.HeaderRuleY), w - Px(20), Px(layout.HeaderRuleY));
        }

        using (var lead = new Pen(theme.Primary, Px(2)))
        {
            g.DrawLine(lead, Px(20), Px(layout.HeaderRuleY), Px(84), Px(layout.HeaderRuleY));
        }

        // Neon frame.
        float half = Px(1.5f) / 2;
        using (var path = FramePath(half, half, w - half, h - half))
        using (var frame = new Pen(Color.FromArgb(210, theme.Primary), Px(1.5f)))
        {
            g.DrawPath(frame, path);
        }

        // Accents: thick primary on the top-left cut, secondary bars top-right, accent bar bottom-left.
        using (var accent = new Pen(theme.Primary, Px(3)))
        {
            g.DrawLine(accent, 0, cut + Px(2), cut + Px(2), 0);
        }

        using (var secondary = new SolidBrush(theme.Secondary))
        {
            g.FillRectangle(secondary, w - Px(160), 0, Px(96), Px(3));
            g.FillRectangle(secondary, w - Px(56), 0, Px(12), Px(3));
        }

        using (var accentBar = new SolidBrush(theme.Accent))
        {
            g.FillRectangle(accentBar, 0, h - Px(3), Px(72), Px(3));
        }

        // Tick marks down the right edge.
        using (var tick = new Pen(Color.FromArgb(140, theme.Dim), Px(1)))
        {
            for (float y = Px(layout.TicksY); y < Px(layout.TicksY + 40); y += Px(6))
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

    private void DisposeFonts()
    {
        titleFont.Dispose();
        nameFont.Dispose();
        bannerFont.Dispose();
        labelFont.Dispose();
        indexFont.Dispose();
        ipFont.Dispose();
    }

    public void Dispose()
    {
        DisposeFonts();
        ellipsis.Dispose();
        staticLayer?.Dispose();
        scanlines?.Dispose();
        calmFrames[0]?.Dispose();
        calmFrames[1]?.Dispose();
    }
}
