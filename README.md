# DesktopSpark

A transparent topmost decoration frame around your Windows desktop. Each monitor gets a
configurable rounded narrow border drawn over every window and the taskbar; the whole
window is click-through, so it never blocks content or steals focus.

## Features

- **Transparent topmost overlay**: one borderless window per monitor
  (`WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_TOPMOST`), fully click-through, drawing a
  rounded narrow frame along the four screen edges and covering the taskbar corners.
- **Border style**: per-side thickness (physical pixels, 0 allowed), inner-hole corner
  radius, border colour (`#RRGGBB`/`#AARRGGBB`) and opacity; the outer corner fill
  follows the border colour.
- **Rounding rule**: inner hole = configured corner radius; outer radius auto-grows to
  radius + max adjacent side thickness (thick borders keep the round corners).
- **Per-app thickness**: thickness rules for the focused window's process or the desktop;
  switching between them transitions smoothly with a 350ms MD3E spatial animation
  (BackEase overshoot, the same motion source as the UI effects).
- **Wallpaper sampling**: border colour follows the sampled average colour of the desktop
  wallpaper (cover-fit scale + 8px-step average); resampled on wallpaper change without
  pressing Apply.
- **DPI aware**: PerMonitorV2, reacts to `WM_DPICHANGED` (instant rescale) and
  `WM_DISPLAYCHANGE` (overlay rebuild).
- **Settings GUI** (M3 Expressive, Material Design in XAML): per-side thickness /
  uniform-thickness switch (default on), corner radius, colour (live swatch), opacity,
  click-through, wallpaper-sampling switch; Apply takes effect immediately. The theme
  (primary/secondary/container roles) is derived from the sampled wallpaper colour and
  follows the desktop; GitHub repo icon button.
- **App settings dialog** (gear button): UI language switch (English default, 中文
  supported, persisted to config), version, config path, and **update check** against the
  rolling nightly release — downloads the matching asset zip and replaces the install
  dir from a detached script, then relaunches.
- **Hotkeys**: `Ctrl+Alt+V` toggle the frame, `Ctrl+Alt+F` open settings; tray icon to
  exit.
- **Start with Windows**: an HKCU `Run` value pointing at the exe is registered on every
  start.

## Configuration

`%AppData%\DesktopSpark\config.json` (defaults written on first run; sample in
`config.sample.json`):

| Key | Meaning |
|---|---|
| `thickness` | border thickness (physical pixels, default for sides without override) |
| `thicknessTop/Right/Bottom/Left` | per-side thickness overrides |
| `cornerRadius` | inner-hole corner radius (physical pixels) |
| `color` | border colour `#RRGGBB` / `#AARRGGBB` |
| `opacity` | border opacity 0..1 |
| `clickThrough` | click-through |
| `allMonitors` | draw the frame on every monitor |
| `uniformThickness` | uniform thickness mode (one value drives all sides, default on) |
| `appThicknessEnabled` | per-app thickness mode (default off) |
| `desktopThickness` | uniform thickness (physical px) while the desktop is focused; null = base thickness |
| `appThickness` | lowercase exe name → uniform thickness (physical px) map |
| `wallpaperColor` | border colour follows the sampled wallpaper average |
| `language` | UI language, `en` (default) or `zh` |

## Build & run

```
dotnet build src/DesktopSpark.App
dotnet run --project src/DesktopSpark.App
```

Output: `src/DesktopSpark.App/bin/Release/net10.0-windows/DesktopSpark.App.exe` (needs
the .NET 10 Desktop Runtime; `DesktopSpark.Interop` is an internal project reference).

## Nightly

`.github/workflows/nightly.yml` builds win-x64 every night at 00:00 (UTC+8) and rolls the
GitHub Release `nightly` (prerelease) with three artifacts; also runnable manually from
the Actions tab:

- **Portable**: self-contained zip (~70 MB, no runtime required) and framework-dependent
  zip (~0.1 MB, needs the .NET 10 Desktop Runtime) — unzip and run.
- **Installer**: Inno Setup exe (per-user, self-contained payload, no runtime, Start-menu
  shortcut, built by `installer/DesktopSpark.iss` on the runner).

The app-settings update check compares this release's publish time with the local exe
write time and replaces the install dir from the matching portable zip.

## Version

Current **v0.1.0** (initial release).