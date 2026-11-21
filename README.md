# ReConfig

[![license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](LICENSE)
[![standard-readme compliant](https://img.shields.io/badge/readme%20style-standard-brightgreen.svg?style=flat-square)](https://github.com/RichardLitt/standard-readme)

A universal in-game config editor for BepInEx 5 Unity games, laid out and styled like ReShade's overlay, in red. Made for Super Battle Golf, built to work in any BepInEx 5 game. Client-side: only you need it.

Press **End** and a panel opens on the left of the screen with every installed mod's settings, the same ones r2modman's *Config editor* shows. Each setting gets the control its metadata calls for: a checkbox, a slider with `<` `>` buttons, a list, a key box, a colour picker or a text box. Changes are saved to the mod's config file straight away, without touching anything else in it, and loaded mods get them while you play. The overlay is its own small GUI drawn with Unity; nothing from ReShade is used or shipped.

## Table of Contents

- [Background](#background)
- [Install](#install)
- [Usage](#usage)
- [Known issues](#known-issues)
- [Building from source](#building-from-source)
- [Files](#files)
- [Maintainers](#maintainers)
- [Contributing](#contributing)
- [License](#license)

## Background

BepInEx mods keep their settings in `.cfg` files under `BepInEx/config`. r2modman can edit them, but that means leaving the game, and you can't see what a change does until you're back in. ReConfig puts the editor in the game, and loaded mods get each change as you make it.

It is modelled on ReShade's overlay: the same docked panel on the left with its tabs in the title bar, the same Home screen (search, list, splitter, editor, *Reload*), the same colour scheme with ReShade's blue accent swapped for a saturated red, ProggyClean text with Fork Awesome icons, the same widgets and the same keys, except that End opens it: ReShade's key is Home, and with both installed one key would open both. ReShade itself (its renderer, effects, add-ons and executables) has nothing to do with it; the overlay is drawn by a small immediate-mode GUI written for this mod, which follows Dear ImGui's metrics and drawing.

ReConfig uses nothing from any particular game. It reads its input from Unity's own GUI events, which every Unity game gets whatever input system it uses, and only references Unity, BepInEx and Harmony. Super Battle Golf, which it was made for, gets one extra: ReConfig uses that game's own input modes to block game input, where other games get the generic ways described under [Blocking game input](#blocking-game-input).

How each part works, and why, is in [docs/design.md](docs/design.md): what was found in Super Battle Golf, ReShade, r2modman and BepInEx, and the decisions taken.

### See Also

- [BepInEx](https://github.com/BepInEx/BepInEx), the mod loader, whose `ConfigFile` every mod's settings come from
- [r2modman](https://github.com/ebkr/r2modmanPlus), the mod manager whose config editor ReConfig matches
- [ReShade](https://github.com/crosire/reshade) and [Dear ImGui](https://github.com/ocornut/imgui), the design references
- [docs/testing.md](docs/testing.md), the checks for a first play session

## Install

### Dependencies

- [BepInEx 5](https://github.com/BepInEx/BepInEx) for Windows x64. Each game's Thunderstore community has its own BepInEx pack; for Super Battle Golf it is `BepInEx-BepInExPack-5.4.2305`.
- A **Unity game that BepInEx 5 can mod**: Unity 2017.4 or newer, on the Mono runtime (.NET 3.5 or .NET 4.x). Games built with IL2CPP (a `GameAssembly.dll` next to the game's `.exe` and no `<Game>_Data/Managed` folder) need BepInEx 6 and aren't supported.
- Run in **Super Battle Golf 1.4.0** (Unity 6000.3), **Helltaker** (Unity 2019.2, legacy Input Manager), **How to Fish** (Unity 6000.4, Input System and legacy input) and **GRITS Racing's demo** (Unity 2017.4, .NET 3.5 runtime, Rewired). Its references were also checked against Unity 2018.4–2022.3. Other games are untested so far; see [Known issues](#known-issues).
- **Client-side only.** It changes nothing for other players.

### With a mod manager

Install `ReConfig` from Thunderstore with r2modman or another Thunderstore mod manager. BepInEx is installed with it as a dependency.

### By hand

Install BepInEx 5 into the game folder and start the game once. Then copy the DLL into the plugins folder:

```
<Game>/
└── BepInEx/
    └── plugins/
        └── ReConfig/
            └── ReConfig.dll
```

The fonts are inside the DLL. To build it yourself, see [Building from source](#building-from-source).

## Usage

A bar at the top-left says *Press 'End' to open the configuration overlay.* for a few seconds after the game starts.

| Key | What it does |
|---|---|
| **End** | Opens and closes the overlay (changeable on the *Settings* tab). |
| **Esc** | Closes an open list or popup, then the overlay. |
| **Ctrl + mouse wheel** | Text size, 0.5× to 4× in steps of 0.25. |
| **Ctrl + click** a slider | Type a value. **Enter** or **Tab** keeps it, **Esc** goes back. |
| **Right-click** a setting | *Reset to default*, *Copy value*, *Copy name*. |
| **Right-click** a mod | *Open file*, *Open folder in explorer*, *Reload from file*, *Reset all to default*. |
| **Drag** the title bar or a tab | Undocks the panel and moves it, as in ImGui. Drop it on the screen's left edge (a red outline shows where) to dock it again. |
| **Double-click** the title bar right of the tabs | Docks or undocks the panel. The menu button at its top-left does the same. |
| **Drag** the panel's edges | The right edge sets the width. Undocked, the bottom edge and the corner grip set the height too. |

While the overlay is open, the game gets no mouse or keyboard input (the game carries on, as with Super Battle Golf's pause menu) and the cursor is free. ReConfig also takes the mouse and keyboard from other mods' in-game windows that use Unity's GUI events (such as ConfigurationManager or UnityExplorer) while it's open.

### Blocking game input

How the game's input is held back while the overlay is open depends on what the game uses. With `General.BlockGameInput` on `Auto` (the default), ReConfig picks when the overlay first opens, and the Settings tab's *Block game input* shows what it picked:

| The game uses | What ReConfig does |
|---|---|
| Super Battle Golf's own input modes | Puts the game in the mode it uses while the Steam overlay is open, and on closing sets the cursor back through the game. Nothing else is touched. |
| The Input System package | Turns off the keyboard and mouse devices (and only those it turned off are turned back on). |
| Unity's legacy Input Manager | Makes key, button, axis and mouse-button reads answer "nothing pressed" (with Harmony). |
| Rewired | Turns off every player's keyboard and mouse maps (and only those it turned off are turned back on). |
| Any of them | Frees the cursor and stops the game from locking or hiding it again. A cursor change the game asks for while the overlay is open is kept and applied when it closes. |

Game input comes back once every key and button is released after closing (or after half a second), so the key that closed the overlay (Esc is many games' pause key) isn't seen by the game. Set `BlockGameInput` to `CursorOnly` if blocking causes trouble in a game (the game then still sees keys and clicks), or `Off` to touch neither input nor cursor.

### Tabs

- **Home** (ReShade's Home): a search box that matches mods, sections, setting names and descriptions; *All settings* / *Changed only*; *Collapse all*. Below, the list of mods, then the settings editor: one tree per mod, its sections as centred headers, each setting's control with its name on the right. A small ↶ button next to a setting means it isn't at its default; click it to reset. Hover a setting for its description, default, range and when the change takes effect, or tick *Descriptions* to show them all. *Reload* reads every file from disk again.
- **Mods**: every config file with its mod's name, version, GUID and whether it is loaded, with buttons to edit, open the file or open its folder. Files that aren't `.cfg` (such as `LightGreen.presets.json`) are listed here and on Home, and open in your editor.
- **Settings**: ReConfig's own settings (below).
- **Log**: BepInEx's log, filterable and colour-coded.
- **About**: versions, the game, and credits.

### Controls

The control comes from the setting's metadata, the way r2modman picks its own, never from the setting's name:

| Setting (as BepInEx writes it) | Control |
|---|---|
| `Boolean` | Checkbox |
| An enum, or `# Acceptable values:` | List with `<` `>` buttons |
| A `[Flags]` enum (`# Multiple values can be set …`) | List with a checkbox per value |
| A number with `# Acceptable value range:` | Slider with `<` `>` buttons |
| A whole number without a range | Number box with `-` `+` |
| A decimal number without a range | Number box |
| `KeyboardShortcut` | Key box: click it, press the key (with any modifiers); Backspace clears it |
| `Color` | Hex box and a swatch that opens R, G, B, A sliders |
| `Vector2`, `Vector3`, `Vector4`, `Quaternion` | A number box per component |
| `String`, and anything else | Text box |

A setting in the file that no loaded code uses (an old or renamed one) is shown as text. If a mod uses ConfigurationManager's attributes, ReConfig honours them: hidden and read-only settings, advanced settings (shown with *Show advanced settings*), order, display names and percentage sliders.

### When changes take effect

Every change is saved when you make it; a slider is saved when you let go of it. Whether the mod uses the new value at once depends on the mod, so each setting's tooltip says which of these it is:

- **Right away**: the mod is loaded and listens for changes (it handles BepInEx's `SettingChanged`).
- **When the mod next reads it**: the mod is loaded and doesn't listen. Many mods read the value each time they need it, so this is usually right away too; some read it once at start-up and need a game restart.
- **Its description mentions a restart**: as the mod says.
- **After a restart**: the mod isn't loaded (disabled in r2modman, or not installed). The change is written to its file for next time.

Mods that watch their own file (LightGreen, for example) pick up changes to files they don't load through BepInEx within a second or so.

### Working alongside r2modman

ReConfig edits the same files r2modman does: the active profile's `BepInEx/config`, since r2modman starts the game with that profile. A change made in r2modman or a text editor while the game runs is picked up before ReConfig writes to that file and shown in the overlay, so neither undoes the other.

When ReConfig writes a file it changes only the value of the setting you changed: the header, comments, blank lines, line endings and other settings stay exactly as they were. (r2modman rewrites the whole file and drops the header line naming the mod; both read each other's files without problems.) Each write goes to a temporary file that then replaces the original, and the first change to a file in each session leaves a backup in `BepInEx/cache/ReConfig/backups/` (the newest 5 per file are kept).

A file that's missing, can't be read, or has lines ReConfig doesn't understand is shown with the problem on its row and in the log; unreadable lines are kept as they are. A value that doesn't fit the setting (letters in a number, a value not in its list) is refused, shown in red with the reason, and the old value stays.

### Settings

ReConfig's own settings are in `BepInEx/config/com.reconfig.cfg`, and on the overlay's *Settings* tab.

| Setting | Default | What it does |
|---|---|---|
| `General.OverlayKey` | `End` | Opens and closes the overlay (not Home, which is ReShade's key). Modifiers can be added, such as `F1 + LeftControl`. |
| `General.ShowSplash` | `true` | Shows the bar with the overlay key at the top-left when the game starts. |
| `General.BlockGameInput` | `Auto` | Keeps the game from reacting to keyboard and mouse while the overlay is open: `Auto`, `CursorOnly` or `Off`. See [Blocking game input](#blocking-game-input). |
| `Overlay.ShowDescriptions` | `false` | Shows each setting's description under it, instead of only when you hover it. |
| `Overlay.ShowAdvanced` | `false` | Shows settings that mods mark as advanced. |
| `Overlay.FontScale` | `0` | Text size as a multiple of 13 px, up to 4. `0` is automatic, like ReShade: 1 below 1440p, 1.5 from 1440p, 2 from 2160p. |
| `Overlay.Alpha` | `1` | Opacity of the whole overlay, 0.1–1. |
| `Overlay.FrameRounding` | `0` | Corner rounding of frames, buttons and windows, 0–12 px. |
| `Overlay.AccentColor` | `D51717FF` | Accent colour as `RRGGBBAA` (alpha is ignored). `F06464FF` is a softer red (ReShade's blue with only the hue changed), `6496F0FF` is ReShade's blue. The colour popup on the *Settings* tab has buttons for all three. |
| `Overlay.ColorSpace` | `Auto` | How the overlay's colours are written to the screen. `Auto` tests the screen when the overlay first draws (and after a resolution change) and picks one; `Gamma` draws the colours unchanged; `Linear` converts them for a screen that converts them back. If the overlay looks much too dark (black background, deep red), choose `Gamma`; if it looks washed out, choose `Linear`. |
| `Layout.PanelWidth` | `0.35` | Width of the panel as a share of the screen, 0.15–0.9. Drag the panel's right edge to change it. |
| `Layout.PanelDocked` | `true` | `true`: the panel is docked on the left at full height, like ReShade's. `false`: it's a window you can move and resize. Dragging the title bar undocks it. |
| `Layout.PanelX`, `Layout.PanelY` | `0.1`, `0.1` | Top-left corner of the undocked panel, as shares of the screen's width and height. At least part of the title bar always stays on screen. |
| `Layout.PanelHeight` | `0.75` | Height of the undocked panel as a share of the screen, 0.15–1. |
| `Layout.EditorHeight` | `0` | Height of the settings editor on Home, in pixels; `0` is automatic. Drag the bar above it to change it. |

## Known issues

- **Tested in four games so far.** ReConfig only uses Unity, BepInEx and Harmony, and everything it references was checked against the libraries of Unity 2017.4, 2018.4, 2019.4, 2020.3, 2021.3, 2022.3 and 6, the .NET 3.5 and .NET 4.x runtimes' libraries, and two versions of Rewired. Besides Super Battle Golf it has been run in Helltaker, How to Fish and GRITS Racing's demo, where every way of blocking game input worked: the legacy Input Manager, the Input System, Rewired and the cursor. If a game misbehaves while the overlay is open, set *Block game input* to *Cursor only* and please report the game.
- **IL2CPP games aren't supported** (they need BepInEx 6).
- **Not in VR.** With a VR mod the overlay is drawn on the desktop window, not in the headset.
- **Mouse and keyboard only**; there is no gamepad navigation, and gamepads aren't blocked while the overlay is open.
- **No plugin reloading.** A setting a mod only reads at start-up needs a game restart; BepInEx 5 has no way to reload a plugin.
- **Hotkeys other mods read** through the legacy Input Manager (BepInEx's `KeyboardShortcut`) or the Input System are blocked while the overlay is open, along with the game's. In Super Battle Golf, where the game's own modes are used instead, hotkeys that mods read straight from the keyboard (such as LightGreen's F8–F11) still work.
- **Other file formats** (`.json`, `.yml`, `.ini`, `.txt`) open in your system's editor instead of being edited in-game; their layout is each mod's own.
- **Colours on other setups.** Many games render in linear colour space, and whether the overlay's colours need converting depends on the surface Unity draws it on, which Unity's API doesn't report reliably. ReConfig tests it by drawing two 4×4 grey squares in the left corners of the screen for one frame and reading them back (you may never see them). If the overlay still looks too dark or washed out, set `Overlay.ColorSpace` by hand.
- **Tested in four games.** Every in-game check in [docs/testing.md](docs/testing.md) passed in Super Battle Golf, and the checks for other games passed in Helltaker, How to Fish and GRITS Racing's demo. Other BepInEx 5 Unity games should work but haven't been tried; if one doesn't, the log and the *Block game input* tooltip say which input layers were used.

## Building from source

You need PowerShell 7 (`pwsh`, which includes the C# compiler) and BepInEx 5's `core` folder; the .NET SDK and the game aren't needed. From the source folder:

```powershell
pwsh ./build.ps1 -BepInExCore "$env:APPDATA\r2modmanPlus-local\SuperBattleGolf\profiles\Default\BepInEx\core" -InstallTo "$env:APPDATA\r2modmanPlus-local\SuperBattleGolf\profiles\Default\BepInEx\plugins"
```

This writes `build/plugins/ReConfig.dll`, with the two fonts from `plugin/res/` embedded, and, with `-InstallTo`, copies it into `<plugins>/ReConfig/`.

ReConfig is compiled against the oldest libraries it supports, so the one DLL runs in every supported game: Microsoft's .NET Framework 3.5 reference assemblies (`Microsoft.NETFramework.ReferenceAssemblies.net35` on nuget.org) and Unity 2018.4's reference modules (`UnityEngine.Modules` 2018.4.36, from BepInEx's NuGet feed). The first build downloads both into `build/refs`. Without internet, download them yourself and pass `-ReferenceDir` with a folder holding `mscorlib.dll`, `System.dll`, `System.Core.dll` and the `UnityEngine*.dll` modules. Don't build against a newer game's own `Managed` folder: the DLL would then need that game's .NET and Unity versions.

Add `-Package` to also write the Thunderstore package, `build/lmkHenlo-ReConfig-<version>.zip`: `manifest.json`, `README.md` and `icon.png` from `thunderstore/`, `ReConfig.dll`, `LICENSE`, `THIRD-PARTY-NOTICES.md` and `CHANGELOG.md`. It stops if `thunderstore/manifest.json` and `Plugin.cs` give different versions.

Each game's Thunderstore community expects its own BepInEx pack as the dependency. For another game, add `-BepInExPack "<Owner>-<PackName>-<version>"` (copied from that community's BepInExPack page) and `-PackageLabel <game>`: the package is the same, with that dependency in its `manifest.json`, written to `build/lmkHenlo-ReConfig-<version>-<game>.zip`.

`plugin/ReConfig.csproj` is for editors and `dotnet build`, with the same references (restored through `nuget.config`) and BepInEx from `-p:BepInExDir=<folder with core\BepInEx.dll>`.

### Tests

The GUI, the config code and the screens don't use Unity, so `tests/Harness` runs them on .NET 8 without the game:

```powershell
cd tests/Harness
dotnet run -c Release -- test      # config reading, writing and control choice, on tests/Harness/Fixtures
dotnet run -c Release -- render    # draws the overlay to out/home_1280x720.png, out/home_2560x1440.png and out/splash.png
```

`render` takes a config folder too, such as your profile's `BepInEx/config`, to see your own mods' settings: it only reads them.

`tools/RefCheck` checks a build against another game before trying it there: every type and member `ReConfig.dll` references must exist in that game's libraries (it only reads them).

```powershell
cd tools/RefCheck
dotnet run -- check ../../build/plugins/ReConfig.dll "<Game>/<Game>_Data/Managed" "<profile>/BepInEx/core"
```

## Files

| File | What it does |
|---|---|
| `build.ps1` | Builds, installs and packages the plugin. |
| `CHANGELOG.md` | Changes in each version, in the [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. Packaged with the mod, so Thunderstore shows it. |
| `docs/design.md` | The audit, the design and the reasons for it. |
| `docs/testing.md` | Checks for a play session. |
| `thunderstore/` | The Thunderstore page (`README.md`), `manifest.json` and `icon.png`. |
| `THIRD-PARTY-NOTICES.md` | Licences for the fonts and the design references. |
| `plugin/ReConfig.csproj` | Project file for editors and `dotnet build`; the build script doesn't need it. |
| `nuget.config` | Package sources for `dotnet build`: nuget.org and BepInEx's feed. |
| `plugin/res/` | ProggyClean and Fork Awesome, embedded in the DLL. |
| `plugin/src/Plugin.cs` | Entry point: opens and closes the overlay, and drives it each frame. |
| `plugin/src/Settings.cs` | ReConfig's own settings. |
| `plugin/src/UI/` | The immediate-mode GUI: fonts and glyph atlas, drawing, windows, popups, widgets, the ReShade style. |
| `plugin/src/Config/` | Finding config files, reading them as r2modman does, choosing controls, and writing changes safely. |
| `plugin/src/Overlay/` | The overlay's screens: title bar and tabs, Home, Mods, Settings, Log, About, the splash bar. |
| `plugin/src/Platform/` | Unity and BepInEx: loaded mods' settings, drawing with Unity, input from Unity's GUI events, fonts, the log. |
| `plugin/src/Platform/Blocking/` | Blocking the game's input while the overlay is open: Super Battle Golf's input modes, the Input System, the legacy Input Manager, Rewired, the cursor. |
| `tests/Harness/` | Tests and screenshots without the game. |
| `tools/RefCheck/` | Checks that a build's references exist in another game's libraries. |

## Maintainers

lmkHenlo, <ps.meiisbei@gmail.com>

## Contributing

Questions, bug reports and contributions are welcome by email to <ps.meiisbei@gmail.com>. Please attach `BepInEx/LogOutput.log` when reporting a problem, a screenshot if something looks wrong, and the config file if a setting shows the wrong control.

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/): `feat:`, `fix:`, `perf:`, `refactor:`, `style:`, `docs:` and `chore:`. Once released, `CHANGELOG.md` will follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

If you edit this README, please follow the [standard-readme](https://github.com/RichardLitt/standard-readme) specification.

## License

[MIT](LICENSE) © 2026 lmkHenlo. The fonts and the design references have their own licences; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
