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

The build treats warnings as errors (including WinForms analyzers such as WFO1000: public properties on controls need `[DesignerSerializationVisibility(Hidden)]`). There are no tests. `install.ps1` publishes a framework-dependent single-file exe to `%LOCALAPPDATA%\Programs\NetworkShow`, stopping any running copy first.

## How it fits together

- `Program.cs`: single-instance guard (`Local\NetworkShowWidget` mutex), then `Application.Run(new TrayContext())`. The app's lifetime is the `TrayContext`, not the form.
- `TrayContext.cs`: owns the `NotifyIcon` (icon drawn at runtime, no .ico file), the form and `WidgetSettings`. All show/hide goes through `SetShown`, which also persists the state. Window placement is restored only if the saved title-bar area is on a connected screen, otherwise bottom-right of the primary screen.
- `WidgetForm.cs`: code-only form (no designer file), auto-sized to its text. Refreshes from `NetworkChange` events (debounced 1 s, marshalled with `BeginInvoke`) plus a 10 s fallback timer. Closing rules: Alt+F4 (`UserClosing`) hides to tray via `HideRequested`; Task Manager / shutdown closes really, and `TrayContext` then exits the app; tray Exit sets `AllowClose` first.
- `NetworkReader.cs`: adapters with `OperationalStatus.Up`, not loopback, every IPv4 unicast address.
- `WidgetSettings.cs`: `%LOCALAPPDATA%\NetworkShow\settings.json` (`X`, `Y`, `Visible`); read/write errors fall back to defaults silently.

## Gotchas

- `VisibleChanged` does not fire reliably when hiding from inside `FormClosing`, which is why visibility state is tracked explicitly in `TrayContext.SetShown` instead.
- A plain `WM_CLOSE` from another program arrives as `CloseReason.TaskManagerClosing`, not `UserClosing`.
