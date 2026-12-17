# NetworkShow

A small Windows widget that shows this PC's current IPv4 addresses, one line per network adapter. It has a neon cyberpunk look with occasional glitch bursts, updates as soon as the network changes, and lives in the system tray.

## Requirements

- Windows 10 or 11 (x64 or ARM)
- The **.NET 10 SDK**, from https://dotnet.microsoft.com/download/dotnet/10.0. The installer builds the app, so the .NET 10 *runtime* alone is not enough.

## Install

Double-click **`install.cmd`** in this folder. It builds the app into `%LOCALAPPDATA%\Programs\NetworkShow`, makes it start when you sign in, and starts it now. No admin rights needed. The first build downloads packages, so it needs an internet connection.

To remove it, double-click **`uninstall.cmd`**. To also forget the window position and theme, run it from a terminal with `-RemoveSettings`:

```powershell
.\uninstall.cmd -RemoveSettings
```

### If the install fails

- **"running scripts is disabled" or "is not digitally signed"**: you ran `install.ps1` directly. Use `install.cmd`, which runs the script anyway, or:
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\install.ps1
  ```
- **"The .NET 10 SDK isn't installed"** or **"'dotnet' command wasn't found"**: install the .NET 10 SDK (not just the runtime) from the link above, close the window, and run `install.cmd` again.
- **The build fails while restoring packages**: check the internet connection; the first build downloads packages from nuget.org.

## Use

- Drag the window from anywhere on it; the position is remembered.
- Alt+F4 hides it to the tray. Click the tray icon (neon "IP") to show or hide it.
- Hover the tray icon to see the addresses; right-click it for Show/Hide and Exit.

## Themes

Three themes are built in:

- **crimson** (default): red, yellow and purple, with the NE TECH banner on top.
- **neon**: cyan, magenta and yellow.
- **capri**: red, green and near-black, after the colours of [Capri](https://github.com/lachydotmcg/capri-desktop) herself.

Pick one from the tray icon's right-click menu (**Theme**), or set `"Theme"` in `%LOCALAPPDATA%\NetworkShow\settings.json`:

```json
{
  "X": 200,
  "Y": 200,
  "Visible": true,
  "Theme": "neon",
  "Animations": "on",
  "AvailableThemes": [ "crimson", "neon", "capri" ],
  "AvailableAnimations": [ "auto", "on", "off" ]
}
```

Changes to the file apply immediately while the widget is running. The `Available...` lists only show the choices; editing them does nothing. An unknown theme name falls back to crimson.

## Animations

The scan beam, blinking, decode effect and glitches are **on** by default. Change it from the tray menu (**Animations**) or with `"Animations"` in settings.json:

- **on**: always animate.
- **off**: a still display.
- **auto** (*Follow Windows* in the menu): animate only when Windows' *Settings → Accessibility → Visual effects → Animation effects* is on.
