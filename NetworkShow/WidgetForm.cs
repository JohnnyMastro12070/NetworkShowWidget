using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace NetworkShow;

/// <summary>
/// Borderless, custom-painted widget window. Drag it anywhere on its surface; click an
/// adapter row to copy its address. Animates (scan beam, blinking, decode, glitch bursts)
/// only while visible, according to the Animations setting.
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
    private readonly System.Windows.Forms.Timer trafficTimer;
    private readonly System.Windows.Forms.Timer copyFlashTimer;
    private readonly TrafficMonitor traffic = new();
    private bool checkingConnection;
    private bool fetchingPublicIp;
    private bool publicIpEnabled;
    private bool started;
    private AdapterFilter adapterFilter = AdapterFilter.None;
    private readonly System.Windows.Forms.Timer publicIpTimer;
    private int pressedRow = -1;
    private Point pressPoint;
    private Bitmap? frame;
    private AnimationMode animationMode;
    private int sizePercent;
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

    public WidgetForm(Theme theme, AnimationMode animationMode, int sizePercent, GlitchLevel glitchLevel)
    {
        this.animationMode = animationMode;
        this.sizePercent = sizePercent;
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

        renderer = new CyberRenderer(CurrentScale(), theme);
        renderer.SetTraffic(traffic);
        glitch = new GlitchEffect(clock.ElapsedMilliseconds, glitchLevel);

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

        // Traffic is sampled once a second, only while the widget is visible.
        trafficTimer = new System.Windows.Forms.Timer { Interval = 1_000 };
        trafficTimer.Tick += (_, _) =>
        {
            traffic.Sample();
            renderer.TrafficUpdated();
            Invalidate();
        };

        // The public address rarely changes on its own; re-check every 5 minutes and after network changes.
        publicIpTimer = new System.Windows.Forms.Timer { Interval = 5 * 60_000 };
        publicIpTimer.Tick += (_, _) => _ = FetchPublicIpAsync();

        copyFlashTimer = new System.Windows.Forms.Timer { Interval = CyberRenderer.CopyFlashMs };
        copyFlashTimer.Tick += (_, _) =>
        {
            copyFlashTimer.Stop();
            renderer.ClearCopied();
            Invalidate();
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

    public void SetGlitchLevel(GlitchLevel level)
    {
        glitch.SetLevel(level, clock.ElapsedMilliseconds);
        if (animate)
        {
            glitch.Trigger(clock.ElapsedMilliseconds, 300);
            StartFramesIfNeeded();
        }
    }

    /// <summary>Resizes the whole widget, keeping its top-left corner where it is.</summary>
    public void SetSizePercent(int percent)
    {
        sizePercent = percent;
        renderer.SetScale(CurrentScale());
        ClientSize = renderer.Size;
        UpdateShape();
        if (animate)
        {
            glitch.Trigger(clock.ElapsedMilliseconds, 350);
            StartFramesIfNeeded();
        }

        Invalidate();
    }

    private float CurrentScale() => DeviceDpi / 96f * sizePercent / 100f;

    private bool ResolveAnimate() => animationMode switch
    {
        AnimationMode.On => true,
        AnimationMode.Off => false,
        _ => WindowsAnimationsEnabled(),
    };

    public void Start()
    {
        started = true;
        RefreshAddresses();
        pollTimer.Start();
        if (publicIpEnabled)
        {
            publicIpTimer.Start();
            _ = FetchPublicIpAsync();
        }
    }

    public void SetAdapterFilter(AdapterFilter filter)
    {
        adapterFilter = filter;
        if (started)
        {
            RefreshAddresses();
        }
    }

    public void SetPublicIpEnabled(bool enabled)
    {
        publicIpEnabled = enabled;
        if (!started)
        {
            return;
        }

        if (enabled)
        {
            publicIpTimer.Start();
            _ = FetchPublicIpAsync();
        }
        else
        {
            publicIpTimer.Stop();
            renderer.SetPublicIp(null, clock.ElapsedMilliseconds, animate);
            FitToRows();
        }
    }

    private async Task FetchPublicIpAsync()
    {
        if (fetchingPublicIp || !publicIpEnabled)
        {
            return;
        }

        fetchingPublicIp = true;
        try
        {
            string? address = await PublicIpMonitor.FetchAsync();
            if (IsDisposed || !publicIpEnabled)
            {
                return;
            }

            long now = clock.ElapsedMilliseconds;
            renderer.SetPublicIp(address, now, animate);
            FitToRows();
            StartFramesIfNeeded();
        }
        finally
        {
            fetchingPublicIp = false;
        }
    }

    /// <summary>Fits the window to the rows after they change.</summary>
    private void FitToRows()
    {
        var size = renderer.Size;
        if (ClientSize != size)
        {
            ClientSize = size;
            UpdateShape();
        }

        Invalidate();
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
            addresses = NetworkReader.GetIPv4Addresses(adapterFilter);
        }
        catch (NetworkInformationException ex)
        {
            addresses = new List<AdapterAddress>();
            error = ex.Message;
        }

        traffic.RefreshAdapters();
        bool changed = renderer.SetData(addresses, error, now, animate);
        if (changed && animate)
        {
            glitch.Trigger(now, 450);
        }

        if (changed && publicIpEnabled)
        {
            _ = FetchPublicIpAsync(); // A new network usually means a new public address.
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
        _ = CheckConnectionAsync();
    }

    private async Task CheckConnectionAsync()
    {
        if (checkingConnection)
        {
            return;
        }

        checkingConnection = true;
        try
        {
            // Runs off the UI thread; the continuation comes back to it.
            var status = await Task.Run(ConnectionMonitor.CheckAsync);
            if (!IsDisposed)
            {
                renderer.SetConnection(status);
                Invalidate();
            }
        }
        finally
        {
            checkingConnection = false;
        }
    }

    private void CopyRow(int index)
    {
        if (renderer.AddressAt(index) is not { } address)
        {
            return;
        }

        try
        {
            Clipboard.SetText(address);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return; // Another program has the clipboard open; nothing to show.
        }

        long now = clock.ElapsedMilliseconds;
        renderer.ShowCopied(index);
        if (animate)
        {
            glitch.Trigger(now, 220);
            StartFramesIfNeeded();
        }

        copyFlashTimer.Stop();
        copyFlashTimer.Start();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            pressedRow = renderer.RowAt(e.Location, ClientSize);
            pressPoint = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (pressedRow >= 0 && e.Button == MouseButtons.Left)
        {
            // Pressed on a row and moved: hand over to a normal window drag instead of copying.
            var drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - pressPoint.X) > drag.Width || Math.Abs(e.Y - pressPoint.Y) > drag.Height)
            {
                pressedRow = -1;
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && pressedRow >= 0 && renderer.RowAt(e.Location, ClientSize) == pressedRow)
        {
            CopyRow(pressedRow);
        }

        pressedRow = -1;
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
            traffic.Sample();
            trafficTimer.Start();
            StartFramesIfNeeded();
        }
        else
        {
            trafficTimer.Stop();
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

    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        // The surface acts as a title bar so the borderless window can be dragged, except the
        // adapter rows, which take clicks (to copy) and start a drag themselves when moved.
        if (m.Msg == WM_NCHITTEST && m.Result == HTCLIENT)
        {
            long lParam = m.LParam.ToInt64();
            var screen = new Point((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));
            bool overRow = renderer.RowAt(PointToClient(screen), ClientSize) >= 0;
            Cursor = overRow ? Cursors.Hand : Cursors.Default;
            if (!overRow)
            {
                m.Result = HTCAPTION;
            }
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
            trafficTimer.Dispose();
            copyFlashTimer.Dispose();
            publicIpTimer.Dispose();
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

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
}
