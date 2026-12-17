using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NetworkShow;

/// <summary>Owns the tray icon and the widget window; the app lives as long as this context.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly WidgetForm form;
    private readonly NotifyIcon trayIcon;
    private readonly ToolStripMenuItem toggleItem;
    private readonly ToolStripMenuItem themeMenu;
    private readonly ToolStripMenuItem animationMenu;
    private readonly ToolStripMenuItem sizeMenu;
    private readonly ToolStripMenuItem glitchMenu;
    private readonly ToolStripMenuItem publicIpItem;
    private readonly ToolStripMenuItem hideVirtualItem;
    private readonly ToolStripMenuItem startupItem;
    private IReadOnlyList<Theme> themes;
    private readonly WidgetSettings settings;
    private readonly FileSystemWatcher? settingsWatcher;
    private readonly System.Windows.Forms.Timer reloadTimer;
    private Icon icon;
    private Theme theme;
    private AnimationMode animationMode;
    private int sizePercent;
    private GlitchLevel glitchLevel;

    public TrayContext()
    {
        settings = WidgetSettings.Load();
        themes = CustomTheme.Catalog(settings.CustomThemes);
        theme = CustomTheme.Find(themes, settings.Theme);
        animationMode = AnimationModes.Parse(settings.Animations);
        sizePercent = WidgetSizes.Normalize(settings.Size);
        glitchLevel = GlitchLevel.Find(settings.Glitch);
        settings.Save(); // Writes Theme and AvailableThemes into older files so the choice is visible.

        form = new WidgetForm(theme, animationMode, sizePercent, glitchLevel);
        form.Moved += SavePosition;
        form.HideRequested += () => SetShown(false);
        form.Refreshed += UpdateTooltip;
        form.SetAdapterFilter(AdapterFilterFrom(settings));
        form.SetPublicIpEnabled(settings.PublicIp);
        // Task Manager "End task", Windows shutdown etc. really close the form: end the app with it.
        form.FormClosed += (_, _) =>
        {
            trayIcon!.Visible = false;
            ExitThread();
        };

        icon = CreateIcon(theme);
        toggleItem = new ToolStripMenuItem("Hide", null, (_, _) => ToggleForm());
        themeMenu = new ToolStripMenuItem("Theme");
        RebuildThemeMenu();

        animationMenu = new ToolStripMenuItem("Animations");
        foreach (var mode in new[] { AnimationMode.Auto, AnimationMode.On, AnimationMode.Off })
        {
            animationMenu.DropDownItems.Add(new ToolStripMenuItem(mode.ToString(), null, (_, _) => SelectAnimationMode(mode)) { Tag = mode });
        }

        UpdateAnimationChecks();

        sizeMenu = new ToolStripMenuItem("Size");
        foreach (int percent in WidgetSizes.Presets)
        {
            sizeMenu.DropDownItems.Add(new ToolStripMenuItem($"{percent}%", null, (_, _) => SelectSize(percent)) { Tag = percent });
        }

        UpdateSizeChecks();

        glitchMenu = new ToolStripMenuItem("Glitch");
        foreach (var level in GlitchLevel.All)
        {
            glitchMenu.DropDownItems.Add(new ToolStripMenuItem(level.DisplayName, null, (_, _) => SelectGlitch(level)) { Tag = level });
        }

        UpdateGlitchChecks();

        publicIpItem = new ToolStripMenuItem("Show public IP", null, (_, _) => SetPublicIp(!settings.PublicIp)) { Checked = settings.PublicIp };
        hideVirtualItem = new ToolStripMenuItem("Hide virtual adapters", null, (_, _) => SetHideVirtual(!settings.HideVirtualAdapters)) { Checked = settings.HideVirtualAdapters };
        startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartup());
        var menu = new ContextMenuStrip();
        menu.Opening += (_, _) =>
        {
            UpdateAnimationChecks(); // Refresh the "Follow Windows (on/off)" label.
            startupItem.Checked = StartupRegistration.IsEnabled(); // install.ps1 / uninstall.ps1 may have changed it.
        };
        menu.Items.Add(toggleItem);
        menu.Items.Add(themeMenu);
        menu.Items.Add(animationMenu);
        menu.Items.Add(glitchMenu);
        menu.Items.Add(sizeMenu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(publicIpItem);
        menu.Items.Add(hideVirtualItem);
        menu.Items.Add(startupItem);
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

        // Apply a theme typed into settings.json without restarting. Editors save in several
        // steps, so changes are debounced and a half-written file is simply skipped.
        reloadTimer = new System.Windows.Forms.Timer { Interval = 400 };
        reloadTimer.Tick += (_, _) =>
        {
            reloadTimer.Stop();
            ReloadThemeFromFile();
        };
        settingsWatcher = CreateSettingsWatcher();
    }

    private FileSystemWatcher? CreateSettingsWatcher()
    {
        try
        {
            var watcher = new FileSystemWatcher(Path.GetDirectoryName(WidgetSettings.FilePath)!, Path.GetFileName(WidgetSettings.FilePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            FileSystemEventHandler onChange = (_, _) => form.BeginInvoke(() =>
            {
                reloadTimer.Stop();
                reloadTimer.Start();
            });
            watcher.Changed += onChange;
            watcher.Created += onChange;
            watcher.Renamed += (_, _) => onChange(null!, null!);
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null; // Live reload is a convenience; the theme still applies on next start.
        }
    }

    private void ReloadThemeFromFile()
    {
        if (!WidgetSettings.TryLoad(out var fromFile))
        {
            return;
        }

        // Custom themes can be added or edited live; a changed colour makes a different Theme.
        settings.CustomThemes = fromFile.CustomThemes;
        themes = CustomTheme.Catalog(fromFile.CustomThemes);
        RebuildThemeMenu();
        var wanted = CustomTheme.Find(themes, fromFile.Theme);
        settings.Theme = fromFile.Theme;
        if (wanted != theme)
        {
            ApplyTheme(wanted);
        }

        bool filterChanged = fromFile.HideVirtualAdapters != settings.HideVirtualAdapters
            || !fromFile.HiddenAdapters.SequenceEqual(settings.HiddenAdapters);
        settings.HideVirtualAdapters = fromFile.HideVirtualAdapters;
        settings.HiddenAdapters = fromFile.HiddenAdapters;
        hideVirtualItem.Checked = settings.HideVirtualAdapters;
        if (filterChanged)
        {
            form.SetAdapterFilter(AdapterFilterFrom(settings));
        }

        if (fromFile.PublicIp != settings.PublicIp)
        {
            settings.PublicIp = fromFile.PublicIp;
            publicIpItem.Checked = settings.PublicIp;
            form.SetPublicIpEnabled(settings.PublicIp);
        }

        var wantedMode = AnimationModes.Parse(fromFile.Animations);
        settings.Animations = fromFile.Animations;
        if (wantedMode != animationMode)
        {
            ApplyAnimationMode(wantedMode);
        }

        int wantedSize = WidgetSizes.Normalize(fromFile.Size);
        settings.Size = fromFile.Size;
        if (wantedSize != sizePercent)
        {
            ApplySize(wantedSize);
        }

        var wantedGlitch = GlitchLevel.Find(fromFile.Glitch);
        settings.Glitch = fromFile.Glitch;
        if (wantedGlitch != glitchLevel)
        {
            ApplyGlitch(wantedGlitch);
        }
    }

    private static AdapterFilter AdapterFilterFrom(WidgetSettings s) => new(s.HideVirtualAdapters, s.HiddenAdapters.ToArray());

    private void SetPublicIp(bool enabled)
    {
        settings.PublicIp = enabled;
        settings.Save();
        publicIpItem.Checked = enabled;
        form.SetPublicIpEnabled(enabled);
    }

    private void ToggleStartup()
    {
        bool wanted = !StartupRegistration.IsEnabled();
        if (StartupRegistration.Set(wanted))
        {
            startupItem.Checked = wanted;
        }
    }

    private void SetHideVirtual(bool hide)
    {
        settings.HideVirtualAdapters = hide;
        settings.Save();
        hideVirtualItem.Checked = hide;
        form.SetAdapterFilter(AdapterFilterFrom(settings));
    }

    private void RebuildThemeMenu()
    {
        themeMenu.DropDownItems.Clear();
        for (int i = 0; i < themes.Count; i++)
        {
            var t = themes[i];
            if (i == Theme.All.Count)
            {
                themeMenu.DropDownItems.Add(new ToolStripSeparator()); // custom themes below the built-ins
            }

            themeMenu.DropDownItems.Add(new ToolStripMenuItem(t.DisplayName, null, (_, _) => SelectTheme(t)) { Tag = t });
        }

        UpdateThemeChecks();
    }

    private void SelectGlitch(GlitchLevel level)
    {
        settings.Glitch = level.Name;
        settings.Save();
        if (level != glitchLevel)
        {
            ApplyGlitch(level);
        }
    }

    private void ApplyGlitch(GlitchLevel level)
    {
        glitchLevel = level;
        form.SetGlitchLevel(level);
        UpdateGlitchChecks();
    }

    private void UpdateGlitchChecks()
    {
        foreach (ToolStripMenuItem item in glitchMenu.DropDownItems)
        {
            item.Checked = item.Tag is GlitchLevel l && l == glitchLevel;
        }
    }

    private void SelectSize(int percent)
    {
        settings.Size = percent;
        settings.Save();
        if (percent != sizePercent)
        {
            ApplySize(percent);
        }
    }

    private void ApplySize(int percent)
    {
        sizePercent = percent;
        form.SetSizePercent(percent);
        UpdateSizeChecks();
    }

    private void UpdateSizeChecks()
    {
        foreach (ToolStripMenuItem item in sizeMenu.DropDownItems)
        {
            item.Checked = item.Tag is int percent && percent == sizePercent;
        }
    }

    private void SelectAnimationMode(AnimationMode mode)
    {
        settings.Animations = mode.ToName();
        settings.Save();
        if (mode != animationMode)
        {
            ApplyAnimationMode(mode);
        }
    }

    private void ApplyAnimationMode(AnimationMode mode)
    {
        animationMode = mode;
        form.SetAnimationMode(mode);
        UpdateAnimationChecks();
    }

    private void UpdateAnimationChecks()
    {
        foreach (ToolStripMenuItem item in animationMenu.DropDownItems)
        {
            var mode = (AnimationMode)item.Tag!;
            item.Checked = mode == animationMode;
            item.Text = mode switch
            {
                AnimationMode.Auto => $"Follow Windows ({(WidgetForm.WindowsAnimationsEnabled() ? "on" : "off")})",
                AnimationMode.On => "On",
                _ => "Off",
            };
        }
    }

    private void SelectTheme(Theme selected)
    {
        settings.Theme = selected.Name;
        settings.Save();
        if (selected != theme)
        {
            ApplyTheme(selected);
        }
    }

    private void ApplyTheme(Theme selected)
    {
        theme = selected;
        form.ApplyTheme(selected);

        var old = icon;
        icon = CreateIcon(selected);
        trayIcon.Icon = icon;
        old.Dispose();

        UpdateThemeChecks();
    }

    private void UpdateThemeChecks()
    {
        foreach (var item in themeMenu.DropDownItems.OfType<ToolStripMenuItem>())
        {
            item.Checked = item.Tag is Theme t && t == theme;
        }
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
            settingsWatcher?.Dispose();
            reloadTimer.Dispose();
            trayIcon.Dispose();
            form.Dispose();
            icon.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>"IP" with a channel-split ghost on a dark tile, in the theme's colours; drawn at runtime so the repo needs no .ico file.</summary>
    private static Icon CreateIcon(Theme theme)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(theme.Background);
            using var font = new Font(Theme.HeadingFamily, 22F, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ghost = new SolidBrush(theme.Secondary);
            using var brush = new SolidBrush(theme.Primary);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("IP", font, ghost, new RectangleF(-1.5f, 0, 32, 30), format);
            g.DrawString("IP", font, brush, new RectangleF(1, 0, 32, 30), format);
            using var bar = new SolidBrush(theme.Accent);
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
