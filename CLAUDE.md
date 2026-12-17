# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

NetworkShow is a small Windows desktop widget that shows the machine's current IPv4 addresses. It is a single .NET 10 WinForms app (`NetworkShow/`, `net10.0-windows`, no NuGet packages) with a tray icon. It replaced an older design (Node.js script writing `ip_data.json` + .NET Framework 4.8/DevExpress viewer, both run by pm2); none of that remains.

It is **not** a Windows service: services can't show windows. It starts at user logon through the `HKCU\...\CurrentVersion\Run` value `NetworkShow`, which `install.ps1` sets.

## Commands

```powershell
dotnet build NetworkShow
```
```powershell
dotnet run --project NetworkShow
```
```powershell
.\install.ps1
```
```powershell
.\uninstall.ps1
```

The build treats warnings as errors (including WinForms analyzers such as WFO1000: public properties on controls need `[DesignerSerializationVisibility(Hidden)]`). There are no tests. `install.ps1` checks for the .NET 10 SDK (runtime alone can't build) and picks `win-x64` or `win-arm64` from the OS architecture, then publishes a framework-dependent single-file exe to `%LOCALAPPDATA%\Programs\NetworkShow`, stopping any running copy first. `install.cmd` / `uninstall.cmd` wrap the scripts with `-ExecutionPolicy Bypass` so they work when double-clicked, under restrictive execution policy, or from a downloaded ZIP; `.gitattributes` keeps them CRLF. Keep the .ps1/.cmd files ASCII-only: Windows PowerShell 5.1 reads BOM-less files as ANSI.

## How it fits together

- `Program.cs`: single-instance guard (`Local\NetworkShowWidget` mutex), then `Application.Run(new TrayContext())`. The app's lifetime is the `TrayContext`, not the form.
- `TrayContext.cs`: owns the `NotifyIcon` (icon drawn at runtime, no .ico file), the form and `WidgetSettings`. All show/hide goes through `SetShown`, which also persists the state. Window placement is restored only if the saved title-bar area is on a connected screen, otherwise bottom-right of the primary screen.
- `WidgetForm.cs`: borderless, custom-painted form (no designer file); `WM_NCHITTEST` → `HTCAPTION` makes the whole surface draggable, and its `Region` gives the cut corners. Sized by `CyberRenderer.Size`. Refreshes from `NetworkChange` events (debounced 1 s, marshalled with `BeginInvoke`) plus a 10 s fallback timer. A frame timer (33 ms during glitches/decodes, 66 ms otherwise) runs only while visible and animating. Animating is the `Animations` setting (`AnimationMode.cs`): `on` (default), `off`, or `auto`, which follows Windows animation effects (`SPI_GETCLIENTAREAANIMATION`). The default is `on` because many laptops have Windows animations off, which made the widget look broken. Closing rules: Alt+F4 (`UserClosing`) hides to tray via `HideRequested`; Task Manager / shutdown closes really, and `TrayContext` then exits the app; tray Exit sets `AllowClose` first.
- `CyberRenderer.cs`: all drawing, in 96-DPI units times a scale. Layers: cached static bitmap (grid, neon frame, accents) → text → cached scanlines → scan beam. Calm frames reuse a fully composed bitmap per blink state (rebuilt when `dataVersion` changes) and the form invalidates only the beam strip; glitch and decode frames are drawn live. `Present` applies glitch slices when copying to the screen.
- `GlitchEffect.cs` schedules random bursts (every 5–14 s, 160–520 ms) and per-frame distortion (RGB split, torn slices, character scramble, flicker); `Trigger` forces one when addresses change. `DecodeText.cs` is the left-to-right "decrypt" reveal for new IPs. `Theme.cs` defines the themes (see below) and picks installed fonts (Bahnschrift, Cascadia Mono, with fallbacks).
- `NetworkReader.cs`: adapters with `OperationalStatus.Up`, not loopback, every IPv4 unicast address.
- `WidgetSettings.cs`: `%LOCALAPPDATA%\NetworkShow\settings.json` (`X`, `Y`, `Visible`, `Theme`, plus a write-only `AvailableThemes` list). Indented, case-insensitive, comments and trailing commas allowed, since users edit it by hand. `TryLoad` reports a failed read so live reload can skip a half-written file instead of resetting.

## Themes

A theme is a `Theme` record: colours by role (`Primary`, `Secondary`, `Accent`, `Alert`, `Banner`, `Text`, `Dim`, `Line`, `Grid`, `Background`), an optional `Title`, and `NameOpacity`. To add one, add a `static readonly Theme` in `Theme.cs` and list it in `Theme.All`; the tray submenu, `AvailableThemes` and name lookup pick it up automatically. Rendering code must use roles, never fixed colours. A non-null `Title` switches `CyberRenderer.Layout` to the taller header (title, then banner).

Switching: the tray Theme submenu, or editing `Theme` in settings.json (the same watcher also applies `Animations`), which `TrayContext` watches (`FileSystemWatcher`, debounced 400 ms). Both go through `TrayContext.ApplyTheme` → `WidgetForm.ApplyTheme` (resize, new `Region`, glitch transition) → `CyberRenderer.SetTheme` (drops cached layers), and redraw the tray icon.

## Gotchas

- `VisibleChanged` does not fire reliably when hiding from inside `FormClosing`, which is why visibility state is tracked explicitly in `TrayContext.SetShown` instead.
- A plain `WM_CLOSE` from another program arrives as `CloseReason.TaskManagerClosing`, not `UserClosing`.
- Keep `OptimizedDoubleBuffer` on even though the renderer has its own frame bitmap: without it GDI+ draws straight to the window DC and idle CPU roughly doubles. Idle cost with it is about 2–3% of one core while visible, near zero while hidden.
- Fonts are created in `GraphicsUnit.Pixel` times the scale, because the off-screen bitmaps are 96 DPI and point sizes would not follow the display DPI.
