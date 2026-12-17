using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace NetworkShow;

internal sealed class WidgetForm : Form
{
    private static readonly string[] Banner =
    {
        "      ___ __________________  ___  __       ",
        "|\\ | |__   | ____________ |  |__  /  ` |__| ",
        "| \\| |___  | ____________ |  |___ \\__, |  | ",
    };

    private const string Rule = "=====================================";

    private readonly Label content;
    private readonly System.Windows.Forms.Timer pollTimer;
    private readonly System.Windows.Forms.Timer debounceTimer;

    /// <summary>Raised after each refresh with the addresses that were shown.</summary>
    public event Action<IReadOnlyList<AdapterAddress>>? Refreshed;

    /// <summary>Raised when the user finishes dragging the window.</summary>
    public event Action? Moved;

    /// <summary>Raised when the user closes the window (Alt+F4); the tray decides to hide it.</summary>
    public event Action? HideRequested;

    /// <summary>Set by the tray before Application.Exit so closing is not turned into hiding.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowClose { get; set; }

    public WidgetForm()
    {
        Text = " ";
        ControlBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.Black;
        Padding = new Padding(6);

        content = new Label
        {
            AutoSize = true,
            BackColor = Color.Black,
            ForeColor = Color.LightGreen,
            Font = new Font("Consolas", 14.25F, FontStyle.Regular, GraphicsUnit.Point),
            UseMnemonic = false,
        };
        Controls.Add(content);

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
        List<AdapterAddress> addresses;
        var text = new StringBuilder();
        foreach (var line in Banner)
        {
            text.AppendLine(line);
        }

        text.AppendLine(Rule);
        text.AppendLine($"🔄 Last Updated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine(Rule);

        try
        {
            addresses = NetworkReader.GetIPv4Addresses();
            if (addresses.Count == 0)
            {
                text.Append("⚠️  No network interfaces found");
            }
            else
            {
                text.AppendJoin(Environment.NewLine, addresses.Select(a => $"🌐 {a.AdapterName}: {a.Address}"));
            }
        }
        catch (NetworkInformationException ex)
        {
            addresses = new List<AdapterAddress>();
            text.AppendLine("❌ Error reading network adapters:");
            text.Append(ex.Message);
        }

        content.Text = text.ToString();
        Refreshed?.Invoke(addresses);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Dark title bar to match the black body (Windows 10 20H1+ / Windows 11).
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        int useDark = 1;
        _ = DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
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
            pollTimer.Dispose();
            debounceTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
