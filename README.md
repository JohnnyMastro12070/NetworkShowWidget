# NetworkShow

A small Windows widget that shows this PC's current IPv4 addresses, one line per network adapter, with each adapter's live download/upload speed and a one-minute graph. The header shows whether you have internet and the round trip to your router. It has a neon cyberpunk look with occasional glitch bursts, updates as soon as the network changes, and lives in the system tray.

## Download (easiest)

1. Open the repository's **Releases** page and download `NetworkShow-<version>-win-x64.zip` (or `win-arm64` for ARM PCs such as Snapdragon laptops).
2. Extract the zip and put `NetworkShow.exe` somewhere it can stay, for example `%LOCALAPPDATA%\Programs\NetworkShow`.
3. Double-click `NetworkShow.exe`. Windows may show "Windows protected your PC" because the exe isn't signed: click **More info**, then **Run anyway**.
4. To start it automatically when you sign in, right-click the tray icon and tick **Start with Windows**.

Nothing else is needed: the exe includes .NET. To update, quit it from the tray, replace the exe and start it again.

## Build from source

### Requirements

- Windows 10 or 11 (x64 or ARM)
- The **.NET 10 SDK**, from https://dotnet.microsoft.com/download/dotnet/10.0. The installer builds the app, so the .NET 10 *runtime* alone is not enough.

### Install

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
- Click a row to copy its IP address.
- The top row (`WAN`) is your **public IP**, the address the internet sees. Turn it off from the tray menu (**Show public IP**) or with `"PublicIp": false`.
- **Hide virtual adapters** in the tray menu leaves out VMware, VirtualBox, Hyper-V, WSL and Docker adapters (VPN adapters stay). To hide particular adapters, list their names in settings.json: `"HiddenAdapters": [ "Bluetooth Network Connection" ]`.
- Each row shows `RX` (download) and `TX` (upload) per second, and a graph of the last minute: the filled area is download, the line upload.
- The header shows `ONLINE // GW 2 MS` (the time to your router), or `LOCAL ONLY` / `NO INTERNET` when Windows reports no internet. Nothing is sent outside your local network to find this out. The only outside request the widget makes is for the public IP: it asks `api.ipify.org` (or `icanhazip.com` as a fallback) when the network changes and every 5 minutes.
- Alt+F4 hides it to the tray. Click the tray icon (neon "IP") to show or hide it.
- Hover the tray icon to see the addresses; right-click it for the options (theme, animations, glitch, size, public IP, hiding virtual adapters, Start with Windows) and Exit.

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
  "Size": 125,
  "Glitch": "high",
  "AvailableThemes": [ "crimson", "neon", "capri" ],
  "AvailableAnimations": [ "auto", "on", "off" ],
  "AvailableSizes": [ 100, 125, 150, 175 ],
  "AvailableGlitch": [ "off", "low", "medium", "high" ]
}
```

Changes to the file apply immediately while the widget is running. The file also holds `PublicIp`, `HideVirtualAdapters`, `HiddenAdapters` and `CustomThemes` (see below). The `Available...` lists only show the choices; editing them does nothing. An unknown theme name falls back to crimson.

### Custom themes

Add your own themes to `"CustomThemes"` in settings.json; they appear in the tray's Theme menu under the built-in ones and update live as you edit them. Start from a built-in theme with `"Base"` and set only the colours you want to change:

```json
"Theme": "matrix",
"CustomThemes": [
  {
    "Name": "matrix",
    "DisplayName": "Matrix",
    "Base": "neon",
    "Primary": "#00ff41",
    "Secondary": "#008f11",
    "Accent": "#d1ff00",
    "Banner": "#00ff41",
    "Text": "#c8ffd0",
    "Line": "#0b3d16"
  }
]
```

| Key | Used for |
|---|---|
| `Background` | Window background |
| `Grid` | Background grid |
| `Line` | Rules and row separators |
| `Primary` | Frame, adapter names, download graph, scan beam |
| `Secondary` | Accent bars, upload rate and graph, glitch tint |
| `Accent` | Online status, row numbers, copy highlight |
| `Alert` | No link / no internet / error |
| `Banner` | The NE TECH banner |
| `Text` | IP addresses |
| `Dim` | Labels and footer |
| `NameOpacity` | Opacity of adapter names, 0 to 1 |
| `Title` | Optional heading above the banner |

Colours are `#RRGGBB`, `#AARRGGBB` or a colour name such as `teal`. A missing or unreadable colour comes from the base theme, and a name that is already taken is ignored.

## Size

The widget is drawn at **125%** by default, on top of Windows' display scaling. Pick 100%, 125%, 150% or 175% from the tray menu (**Size**), or set `"Size"` in settings.json to any percentage from 75 to 300.

## Glitch

How much the widget glitches on its own, from the tray menu (**Glitch**) or `"Glitch"` in settings.json:

- **high** (default): a burst every 1–4 seconds, single broken frames in between, heavy tearing and pixel-noise blocks.
- **medium**: a burst every 2.5–7 seconds, with occasional single broken frames.
- **low**: an occasional burst every 5–14 seconds.
- **off**: no glitches on their own, only a short one when an address changes or you copy one.

Glitches are part of the animations, so with `"Animations": "off"` there are none.

## Animations

The scan beam, blinking, decode effect and glitches are **on** by default. Change it from the tray menu (**Animations**) or with `"Animations"` in settings.json:

- **on**: always animate.
- **off**: a still display.
- **auto** (*Follow Windows* in the menu): animate only when Windows' *Settings → Accessibility → Visual effects → Animation effects* is on.
