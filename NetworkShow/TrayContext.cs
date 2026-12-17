using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NetworkShow;

/// <summary>Owns the tray icon and the widget window; the app lives as long as this context.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly WidgetForm form;
    private readonly NotifyIcon trayIcon;
    private readonly Icon icon;
    private readonly ToolStripMenuItem toggleItem;
    private readonly WidgetSettings settings;

    public TrayContext()
    {
        settings = WidgetSettings.Load();

        form = new WidgetForm();
        form.Moved += SavePosition;
        form.HideRequested += () => SetShown(false);
        form.Refreshed += UpdateTooltip;
        // Task Manager "End task", Windows shutdown etc. really close the form: end the app with it.
        form.FormClosed += (_, _) =>
        {
            trayIcon!.Visible = false;
            ExitThread();
        };

        icon = CreateIcon();
        toggleItem = new ToolStripMenuItem("Hide", null, (_, _) => ToggleForm());
        var menu = new ContextMenuStrip();
        menu.Items.Add(toggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => Exit()));

        trayIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "NetworkShow",
            ContextMenuStrip = menu,
            Visible = true,
        };
        trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleForm();
            }
        };

        _ = form.Handle; // Create the handle so network events can be marshalled even while hidden.
        form.Start();
        PlaceForm();

        SetShown(settings.Visible);
    }

    private void PlaceForm()
    {
        var size = form.Size;
        if (settings.X is int x && settings.Y is int y)
        {
            var saved = new Rectangle(new Point(x, y), size);
            // Restore only if a decent part of the window (its title bar area) is on a connected screen.
            var grip = new Rectangle(saved.X, saved.Y, Math.Min(size.Width, 100), 30);
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(grip)))
            {
                form.Location = saved.Location;
                return;
            }
        }

        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
        form.Location = new Point(area.Right - size.Width - 12, area.Bottom - size.Height - 12);
    }

    private void SavePosition()
    {
        settings.X = form.Left;
        settings.Y = form.Top;
        settings.Save();
    }

    private void ToggleForm() => SetShown(!form.Visible);

    private void SetShown(bool shown)
    {
        if (shown)
        {
            form.Show();
            form.Activate();
        }
        else
        {
            form.Hide();
        }

        toggleItem.Text = shown ? "Hide" : "Show";
        if (settings.Visible != shown)
        {
            settings.Visible = shown;
            settings.Save();
        }
    }

    private void UpdateTooltip(IReadOnlyList<AdapterAddress> addresses)
    {
        string text = addresses.Count == 0
            ? "NetworkShow: no network"
            : "NetworkShow\n" + string.Join("\n", addresses.Select(a => a.Address));

        // NotifyIcon.Text is limited to 127 characters.
        trayIcon.Text = text.Length > 127 ? text[..127] : text;
    }

    private void Exit()
    {
        if (form.Visible)
        {
            SavePosition();
        }

        trayIcon.Visible = false;
        form.AllowClose = true;
        form.Close();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            trayIcon.Dispose();
            form.Dispose();
            icon.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Neon "IP" with a magenta ghost on a dark tile, drawn at runtime so the repo needs no .ico file.</summary>
    private static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.Background);
            using var font = new Font(Theme.HeadingFamily, 22F, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ghost = new SolidBrush(Theme.Magenta);
            using var brush = new SolidBrush(Theme.Cyan);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("IP", font, ghost, new RectangleF(-1.5f, 0, 32, 30), format);
            g.DrawString("IP", font, brush, new RectangleF(1, 0, 32, 30), format);
            using var bar = new SolidBrush(Theme.Yellow);
            g.FillRectangle(bar, 4, 28, 24, 3);
        }

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
