# DesktopSpark

**English** | [中文](README.zh-CN.md)

A transparent topmost decoration frame around your Windows desktop. Each monitor gets a
configurable rounded narrow border drawn over every window and the taskbar; the whole
window is click-through, so it never blocks content or steals focus.

![DesktopSpark border frame](docs/screenshot.png)

![Border settings dialog](docs/screenshot-settings.png)

## Features

- **Transparent topmost overlay**: one borderless window per monitor
  (`WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_TOPMOST`), fully click-through, drawing a
  rounded narrow frame along the four screen edges and covering the taskbar corners.
- **Border style**: per-side thickness (physical pixels, 0 allowed), inner-hole corner
  radius, border colour (`#RRGGBB`/`#AARRGGBB`) and opacity; the outer corner fill
  follows the border colour.
- **Rounding rule**: inner hole = configured corner radius; outer radius auto-grows to
  radius + max adjacent side thickness (thick borders keep the round corners).
- **Per-app profiles**: each profile bundles border thickness (uniform or per-side), corner
  radius, colour, opacity, click-through and wallpaper-colour sampling; the focused window's
  process (or the desktop) selects its profile and switching between them applies the whole
  profile with a 350ms MD3E spatial animation on the thickness (BackEase overshoot, the same
  motion source as the UI effects).
- **Wallpaper sampling**: border colour follows the sampled average colour of the desktop
  wallpaper (cover-fit scale + 8px-step average); resampled on wallpaper change without
  pressing Apply.
- **DPI aware**: PerMonitorV2, reacts to `WM_DPICHANGED` (instant rescale) and
  `WM_DISPLAYCHANGE` (overlay rebuild).
- **Hotkeys**: `Ctrl+Alt+V` toggle the frame, `Ctrl+Alt+F` open settings; tray icon to
  exit.
- **Start with Windows**: an HKCU `Run` value pointing at the exe is registered on every
  start.
- **Border widgets**: clickable widgets rendered on the border bands, imported as standalone
  C# DLL plugins (samples: a clock and the Basalt decode-speed readout); each placement is
  editable per profile and can follow the border thickness. See [Widgets](#widgets).

## Configuration

`%AppData%\DesktopSpark\config.json` (defaults written on first run; sample in
`config.sample.json`):

| Key | Meaning |
|---|---|
| `default` | default profile: `uniformThickness`, `thickness` (+ optional per-side `thicknessTop/Right/Bottom/Left`), `cornerRadius`, `color`, `opacity`, `clickThrough`, `wallpaperColor`, `followWidgets`, `widgets` |
| `desktop` | profile used while the desktop is focused (same shape as `default`); null = use `default` |
| `apps` | lowercase exe name → profile (same shape as `default`) map, e.g. `{"chrome.exe": {...}}` |
| `language` | UI language, `en` (default) or `zh` |
| `allMonitors` | draw the frame on every monitor |

## Widgets

Widgets are standalone C# DLL plugins rendered on the border bands. Every edge can hold any
number of widgets, and the same widget can be placed on the same edge several times within a
profile.

### Bundled widgets (open source)

| Widget | Repo | Release |
|---|---|---|
| Clock — digital clock on the band | [DesktopSpark-Widget-Clock](https://github.com/bushidiao/DesktopSpark-Widget-Clock) | [v1.0.0](https://github.com/bushidiao/DesktopSpark-Widget-Clock/releases/tag/v1.0.0) |
| Basalt Speed — live tok/s from a llama.cpp-style /metrics endpoint | [DesktopSpark-Widget-BasaltSpeed](https://github.com/bushidiao/DesktopSpark-Widget-BasaltSpeed) | [v1.0.0](https://github.com/bushidiao/DesktopSpark-Widget-BasaltSpeed/releases/tag/v1.0.0) |

Download the DLL from the release and drop it into `%APPDATA%\DesktopSpark\widgets\`, or import
it from the settings dialog. Both repos include the host contract package and the full plugin
source (GPL-3.0).

### Importing and editing

The Home settings dialog has a **Widgets** section at the bottom:

- **Add widget** appends a placement of a registered widget to the current profile (a
  snackbar tells you to import first when nothing is imported yet).
- **Import widget…** picks a `.dll`, validates it (it must contain an instantiable
  `ISparkWidget` with a non-blank `Id`), then copies it into
  `%APPDATA%\DesktopSpark\widgets\`; that directory is rescanned automatically on every
  startup. Success shows a "Widget imported" snackbar; failures show the reason.
- Each placement gets one editor block: a widget dropdown (registered widgets sorted by
  display name), an edge dropdown (top/right/bottom/left), a round remove button, a position
  % field (0–100, normalized along the edge), a **Follow thickness** checkbox, a size field,
  and editors for the widget's declared settings (Text/Integer boxes, Boolean checkboxes,
  Choice dropdowns).

**Follow default**: non-default profiles (desktop / per-app) show a bare checkbox in the
widgets section header, matching the other follow switches: checked = edit this profile's own
widget list; unchecked = display the default profile's list read-only (grayed out). The
default profile shows no checkbox.

### Layout and sizing

- `offset` (0..1) maps onto the straight segment between the two corner radii, clamped inside
  the edge; the widget is centered across the band thickness.
- Band size in DIPs = `followThickness ? thicknessDip * sizeFactor : size / scale`
  (`sizeFactor` clamped to 0.1–8; `size` is physical pixels and used only when not following
  thickness). Along-edge size = band size × the widget's `PreferredAspect`. With
  follow-thickness checked, the widget scales with the border thickness using the same 350ms
  spatial curve as profile switches.
- Widgets are **clickable**: each placement is a separate transparent topmost host window that
  never activates or takes foreground focus (so clicks don't trigger focus-based profile
  switching), and they stay clickable even when the profile has click-through enabled. They
  hide together with the frame on `Ctrl+Alt+V`. Unregistered/missing widget ids are skipped
  without crashing.

### Configuration schema

New per-profile fields (older configs stay valid — missing fields mean no widgets):

```json
{
  "default": {
    "followWidgets": false,
    "widgets": [
      {
        "widgetId": "clock",
        "edge": "top",
        "offset": 0.5,
        "followThickness": true,
        "sizeFactor": 1.0,
        "size": 32,
        "settings": { "format": "HH:mm:ss" }
      }
    ]
  }
}
```

- `followWidgets`: non-default profiles only; `true` = follow the default profile's list.
- `widgets`: placement list. `size` is only used when `followThickness: false` (physical
  pixels); `settings` is a string dictionary — missing/blank values fall back to the widget's
  declared defaults. New profiles cloned from the default deep-copy the widget list too.

### Sample widgets

Two ready-made plugins live in [`samples/`](samples/README.md):

| Widget | Id | What it shows |
|---|---|---|
| `samples/Widgets.Clock` | `clock` | Current time (`HH:mm:ss`, configurable `format`; invalid formats fall back). Left-click copies the time to the clipboard. |
| `samples/Widgets.BasaltSpeed` | `basalt-speed` | Live Basalt engine decode speed. |

`basalt-speed` polls `GET {baseUrl}/metrics` (no auth): `history.tok_s` is per-second
token/s, where `0` means no generation that second; `mode=current` takes the last non-zero
value, `mode=average` the mean of the last `averageWindow` non-zero values. It shows `idle`
when `models[0].status.value == "sleeping"` or no non-zero sample exists, and `offline` on
request failure/timeout/non-2xx/invalid JSON. Poll interval `pollSeconds` is clamped to
5–60s (the service asks for one request per 5–15s, not every second); left-click forces an
immediate refresh. Settings: `baseUrl` (default `http://127.0.0.1:8080`; cross-device setups
can use a tailnet address such as
`https://desktop-ptb0vd3.tail878a30.ts.net:8443`), `pollSeconds` (default 5), `mode`
(default `current`), `averageWindow` (default 10).

Build and import:

```
dotnet build samples\Widgets.Clock -c Release
dotnet build samples\Widgets.BasaltSpeed -c Release
```

Then import each output DLL (e.g.
`samples\Widgets.Clock\bin\Release\net10.0-windows\Widgets.Clock.dll`) via **Import widget…**.

### Writing your own widget

Create a `net10.0-windows` class library with `UseWPF`, reference
`src/DesktopSpark.Widgets/DesktopSpark.Widgets.csproj` with `<Private>false</Private>` (don't
copy `DesktopSpark.Widgets.dll` into the widgets folder), and implement
`public sealed class X : ISparkWidget`: stable unique `Id`, `DisplayName`,
`PreferredAspect` (along-edge size ÷ band size), a declarative `Settings` list, and
`CreateView(WidgetContext)` returning a `FrameworkElement`. Build the visual in pure code
(not XAML/BAML), wrap content in a `Viewbox` so it scales with the host rectangle, use
`ctx.Environment.ForegroundColor` for the border colour and subscribe to
`ctx.EnvironmentChanged` to update it; start/stop your timers and polling in `Loaded`/
`Unloaded`. One DLL may contain multiple widget classes; on id conflicts the first loader
wins. Imported plugins run inside the app process — only import DLLs you trust.

## Build & run

```
dotnet build src/DesktopSpark.App
dotnet run --project src/DesktopSpark.App
```

Output: `src/DesktopSpark.App/bin/Release/net10.0-windows/DesktopSpark.App.exe` (needs
the .NET 10 Desktop Runtime; `DesktopSpark.Interop` is an internal project reference).