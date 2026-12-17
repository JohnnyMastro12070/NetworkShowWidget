using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace NetworkShow;

/// <summary>
/// Borderless, custom-painted widget window. Drag it anywhere on its surface.
/// Animates (scan beam, blinking, decode, glitch bursts) only while visible and
/// only if Windows animations are turned on.
/// </summary>
internal sealed class WidgetForm : Form
{
    private const int FastFrameMs = 33;  // during glitches and decodes
    private const int IdleFrameMs = 66;  // scan beam and blinking only

    private readonly CyberRenderer renderer;
    private readonly GlitchEffect glitch;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer frameTimer;
    private readonly System.Windows.Forms.Timer pollTimer;
    private readonly System.Windows.Forms.Timer debounceTimer;
    private Bitmap? frame;
    private AnimationMode animationMode;
    private bool animate;
    private bool wasLive = true;
    private bool lastBlinkOn;
    private Rectangle lastBeam;

    /// <summary>Raised after each refresh with the addresses that were shown.</summary>
    public event Action<IReadOnlyList<AdapterAddress>>? Refreshed;

    /// <summary>Raised when the user finishes dragging the window.</summary>
    public event Action? Moved;

    /// <summary>Raised when the user closes the window (Alt+F4); the tray decides to hide it.</summary>
    public event Action? HideRequested;

    /// <summary>Set by the tray before Application.Exit so closing is not turned into hiding.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowClose { get; set; }

    public WidgetForm(Theme theme, AnimationMode animationMode)
    {
        this.animationMode = animationMode;
        animate = ResolveAnimate();
        Text = "NetworkShow";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        ShowIcon = false;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = theme.Background;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

        renderer = new CyberRenderer(DeviceDpi / 96f, theme);
        glitch = new GlitchEffect(clock.ElapsedMilliseconds);

        frameTimer = new System.Windows.Forms.Timer { Interval = IdleFrameMs };
        frameTimer.Tick += (_, _) => OnFrame();

        pollTimer = new System.Windows.Forms.Timer { Interval = 10_000 };
        pollTimer.Tick += (_, _) => RefreshAddresses();

        // NetworkChange events arrive in bursts on a thread-pool thread; collapse them into one refresh.
        debounceTimer = new System.Windows.Forms.Timer { Interval = 1_000 };
        debounceTimer.Tick += (_, _) =>
        {
            debounceTimer.Stop();
            RefreshAddresses();
        };

        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;

        ResizeEnd += (_, _) => Moved?.Invoke();
    }

    /// <summary>Switches theme live, resizing if the new theme adds or removes the title, with a glitch as the transition.</summary>
    public void ApplyTheme(Theme theme)
    {
        BackColor = theme.Background;
        renderer.SetTheme(theme);

        var size = renderer.Size;
        if (ClientSize != size)
        {
            ClientSize = size;
            UpdateShape();
        }

        if (animate)
        {
            glitch.Trigger(clock.ElapsedMilliseconds, 500);
            StartFramesIfNeeded();
        }

        Invalidate();
    }

    /// <summary>Switches animations on, off or back to following Windows, immediately.</summary>
    public void SetAnimationMode(AnimationMode mode)
    {
        animationMode = mode;
        animate = ResolveAnimate();
        if (animate)
        {
            StartFramesIfNeeded();
        }
        else
        {
            frameTimer.Stop();
        }

        Invalidate();
    }

    private bool ResolveAnimate() => animationMode switch
    {
        AnimationMode.On => true,
        AnimationMode.Off => false,
        _ => WindowsAnimationsEnabled(),
    };

    public void Start()
    {
        RefreshAddresses();
        pollTimer.Start();
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        if (!IsHandleCreated || IsDisposed)
        {
            return;
        }

        BeginInvoke(() =>
        {
            debounceTimer.Stop();
            debounceTimer.Start();
        });
    }

    private void RefreshAddresses()
    {
        animate = ResolveAnimate();
        long now = clock.ElapsedMilliseconds;

        List<AdapterAddress> addresses;
        string? error = null;
        try
        {
            addresses = NetworkReader.GetIPv4Addresses();
        }
        catch (NetworkInformationException ex)
        {
            addresses = new List<AdapterAddress>();
            error = ex.Message;
        }

        bool changed = renderer.SetData(addresses, error, now, animate);
        if (changed && animate)
        {
            glitch.Trigger(now, 450);
        }

        var size = renderer.Size;
        if (ClientSize != size)
        {
            ClientSize = size;
            UpdateShape();
        }

        Invalidate();
        StartFramesIfNeeded();
        Refreshed?.Invoke(addresses);
    }

    private void OnFrame()
    {
        if (!Visible || !animate)
        {
            frameTimer.Stop();
            return;
        }

        long now = clock.ElapsedMilliseconds;
        var size = ClientSize;
        glitch.Update(now, size.Width, size.Height);
        bool live = glitch.Active || renderer.IsDecoding(now);
        bool blinkOn = CyberRenderer.IsBlinkOn(now, animate);
        frameTimer.Interval = live ? FastFrameMs : IdleFrameMs;

        // Calm frames only change where the beam was and is now; repaint just that strip.
        var beam = renderer.BeamBounds(size, now);
        if (live || wasLive || blinkOn != lastBlinkOn)
        {
            Invalidate();
        }
        else
        {
            Invalidate(Rectangle.Union(lastBeam, beam));
        }

        wasLive = live;
        lastBlinkOn = blinkOn;
        lastBeam = beam;
    }

    private void StartFramesIfNeeded()
    {
        if (Visible && animate && !frameTimer.Enabled)
        {
            frameTimer.Start();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            StartFramesIfNeeded();
        }
        else
        {
            frameTimer.Stop();
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Everything is painted in OnPaint from one buffer.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var size = ClientSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        if (frame is null || frame.Size != size)
        {
            frame?.Dispose();
            frame = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        }

        // The clip keeps calm-frame strip repaints cheap.
        using (var g = Graphics.FromImage(frame))
        {
            g.SetClip(e.ClipRectangle);
            renderer.Render(g, size, clock.ElapsedMilliseconds, glitch, animate);
        }

        renderer.Present(e.Graphics, frame, glitch);
    }

    private void UpdateShape()
    {
        var old = Region;
        Region = renderer.CreateShape(ClientSize);
        old?.Dispose();
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x0084;
        const int HTCLIENT = 1;
        const int HTCAPTION = 2;

        base.WndProc(ref m);

        // The whole surface acts as a title bar, so the borderless window can be dragged.
        if (m.Msg == WM_NCHITTEST && m.Result == HTCLIENT)
        {
            m.Result = HTCAPTION;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 hides to the tray; only the tray's Exit really closes.
        // CloseReason.None covers a plain WM_CLOSE from another program; a closed form could not be shown again.
        if (!AllowClose && e.CloseReason is CloseReason.UserClosing or CloseReason.None)
        {
            e.Cancel = true;
            HideRequested?.Invoke();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            frameTimer.Dispose();
            pollTimer.Dispose();
            debounceTimer.Dispose();
            renderer.Dispose();
            frame?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Settings → Accessibility → Visual effects → Animation effects.</summary>
    public static bool WindowsAnimationsEnabled()
    {
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        bool enabled = true;
        return !SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref enabled, 0) || enabled;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
}
