# NetworkShow

A small Windows widget that shows this PC's current IPv4 addresses, one line per network adapter. It has a neon cyberpunk look with occasional glitch bursts, updates as soon as the network changes, and lives in the system tray.

## Requirements

- Windows 10 or 11
- .NET 10 SDK (to build) or .NET 10 Desktop Runtime (to run)

## Install

From a PowerShell window in this folder:

```powershell
.\install.ps1
```

This builds the app into `%LOCALAPPDATA%\Programs\NetworkShow`, makes it start when you sign in, and starts it now. No admin rights needed. Run `.\uninstall.ps1` to remove it (add `-RemoveSettings` to also forget the window position).

## Use

- Drag the window from anywhere on it; the position is remembered.
- Alt+F4 hides it to the tray. Click the tray icon (neon "IP") to show or hide it.
- Hover the tray icon to see the addresses; right-click it for Show/Hide and Exit.

## Themes

Three themes are built in:

- **crimson** (default): red, yellow and purple, with the NE TECH banner on top.
- **neon**: cyan, magenta and yellow, with a NETWORK//SHOW heading.
- **capri**: red, green and near-black, after the colours of [Capri](https://github.com/lachydotmcg/capri-desktop) herself.

Pick one from the tray icon's right-click menu (**Theme**), or set `"Theme"` in `%LOCALAPPDATA%\NetworkShow\settings.json`:

```json
{
  "X": 200,
  "Y": 200,
  "Visible": true,
  "Theme": "neon",
  "AvailableThemes": [ "crimson", "neon", "capri" ]
}
```

Changes to the file apply immediately while the widget is running. `AvailableThemes` only lists the choices; editing it does nothing. An unknown name falls back to crimson.
