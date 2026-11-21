# ReConfig: technical audit and design

This is the audit and plan written before ReConfig was built, kept up to date with what was built. It records what was found in the game, ReShade, r2modman and BepInEx, the decisions that follow from it, and how each requirement is checked.

ReConfig was built for Super Battle Golf and then made game-neutral (section 1.6 and section 7): it references only Unity, BepInEx and Harmony, reads its input from IMGUI events, and blocks game input through whichever layer fits the game, with Super Battle Golf's own input modes as one of them.

## 1. Audit

### 1.1 The modding environment

| Item | Found |
|---|---|
| Game | Super Battle Golf 1.4.0-798, Windows x64 |
| Engine | Unity 6000.3.27f2, **Mono** scripting backend (`Super Battle Golf_Data/Managed/*.dll`), URP |
| Mod loader | BepInEx 5.4.23.5 (Thunderstore `BepInEx-BepInExPack-5.4.2305`), Harmony (HarmonyX) |
| Mod manager | r2modman. Profiles live in `%APPDATA%\r2modmanPlus-local\SuperBattleGolf\profiles\<profile>`; the game is started with that profile's `BepInEx` folder, so `BepInEx.Paths.ConfigPath` is the profile's `BepInEx\config` |
| Input | Unity **Input System** package (`Unity.InputSystem.dll`); the game's own `GameControls` action maps are switched by `InputManager` |
| Game UI | uGUI + TextMeshPro. IMGUI (`UnityEngine.IMGUIModule`) is present and only used by the game for debug drawing; other mods (LightGreen, Autopilot) draw small IMGUI overlays |
| Installed configs (Default profile) | `BepInEx.cfg`, `com.autopilot.cfg`, `com.lightgreen.cfg`, `com.lmkhenlo.lobbyeos.cfg`, `com.slidersens.cfg`, `com.vctextlobby.cfg`, `com.sbgvr.cfg`, `raicuparta.uuvr-modern.cfg`, plus `LightGreen.presets.json` / `LightGreen.filters.json` |

What the configs contain (all written by BepInEx's `ConfigFile`): `Boolean`, `Int32`, `Single`, `String`, `KeyboardShortcut`, `Color` and enum settings; ranges (`# Acceptable value range: From 0.05 to 1`), value lists (`# Acceptable values: Off, Everyone, Ahead, Retaliate`), and *orphaned* entries (Autopilot's `[Humanize]` section: values kept in the file that no loaded code binds). SBGVR and UUVR are installed but disabled, so their files exist with no plugin in memory. LightGreen polls its own file and reloads it within a second of a save.

### 1.2 How the game routes input (decompiled `InputManager`, `CursorManager`)

`InputManager.EnableMode(InputMode)` / `DisableMode` keep a bit mask; the highest-priority bit decides which action maps are on and whether the cursor is locked. `ForceDisabled` (4096) and `SteamOverlay` (2048) both switch **every** map off, disable the uGUI `InputSystemUIInputModule`, and free the cursor.

* The game itself toggles `ForceDisabled` around course loads, match starts and disconnects (13 call sites), so an overlay that set and cleared it could re-enable input in the middle of a load.
* `SteamOverlay` is toggled only from `GameManager.IsSteamOverlayActiveChanged`, and `GameManager.IsSteamOverlayActive` says whether the game wants it.

**Decision:** in Super Battle Golf, while the overlay is open, ReConfig sets the `SteamOverlay` bit (only if it isn't set), re-asserts it if the Steam overlay closes meanwhile, and clears it on close only if it set it and the Steam overlay isn't open; then it sets the cursor back with `CursorManager.SetCursorLock(CursorManager.CursorLocked)`. The cursor is also freed in `LateUpdate`, because photo mode calls `CursorManager.SetCursorLock` directly. These members are found by reflection (`Platform/Blocking/SuperBattleGolfLayer.cs`), so ReConfig doesn't need the game to build; if a game update renames them, the generic layers (section 7) are used instead.

### 1.3 ReShade's overlay (source in `reshade-main`)

ReShade draws its overlay with Dear ImGui. What gives it its look:

* **Layout:** a dock space split 35 % / 65 %; the overlay windows (*Home, Add-ons, Settings, Statistics, Log, About*) are docked as tabs in the left node, so the overlay is a full-height panel on the left with a tab strip on top. The tab strip sits in a title bar (`TitleBgActive`) with the dock-node menu button at its left, rounded-top tabs (`TabRounding` 5) and a 1 px line under them in the selected tab's colour.
* **Home:** preset bar; search box + *Active to top* + *Collapse all*; the effect list in a bordered child; a 5 px splitter; the variable editor in a bordered child (each effect a tree node with *Reset all to default*, categories as centred tree nodes, widgets at 65 % of the width with the label on the right, a small ↶ button when a value isn't its default, a right-click *Reset to default* menu, tooltips for descriptions); *Reload* and *Performance Mode* at the bottom.
* **Widgets:** `slider_with_buttons` (slider + `<` `>`), `combo_with_buttons` (combo + `<` `>`), checkboxes, `key_input_box` (click, press a key; Backspace clears), `confirm_button` (popup asking *Yes / No*).
* **Style** (`StyleIndex` 2, the default): text 220/220/220, window 30/30/30, frames 40/40/40, every accent `ImColor(100,150,240)` at a fixed alpha per role (button 0.44, hovered 0.86, header 0.76, title 0.58, check mark 0.80, slider grab 0.78, …). ReConfig keeps the roles and alphas and changes only the accent colour, to red `213,23,23`. Its first red, `240,100,100` (ReShade's blue with only the hue turned), blends to a dull salmon at those alphas over the 30 grey (buttons 122/61/61), so the default is a saturated red (buttons 111/27/27, title bar 136/26/26, slider grabs 174/25/25); `240,100,100` stays as the *Soft red* choice. All rounding 0 except tabs; no window border; ImGui spacing (window padding 8, frame padding 4×3, item spacing 8×4).
* **Font:** ProggyClean 13 px plus Fork Awesome icons merged at the same size; the font scale defaults to 1.5 at 1440p and 2.0 at 2160p, and *Ctrl + mouse wheel* changes it.
* **Splash:** a translucent bar at the top-left at start-up: name and version, then *Press 'Home' to open the configuration overlay.* in a progress-bar frame. *Home* toggles the overlay, *Esc* closes it. **Decision:** ReConfig keeps *Esc* but opens with *End* by default, so a game with ReShade installed doesn't open both overlays on one key (`General.OverlayKey` changes it).

ReShade's renderer, effect runtime, add-on system and executables are not used or shipped. ReConfig re-implements the look on Unity.

### 1.4 r2modman and Thunderstore conventions (source in `r2modmanPlus-develop`)

* Config files: every `.cfg/.txt/.json/.yml/.yaml/.ini` in the profile; `.cfg` files get the entry editor, the rest a raw text editor.
* Parsing (`ConfigUtils.ts`): `[Section]` headers; `##` lines are the description; `#` lines are metadata; `Key = Value` (split at the first `=`).
* Control choice (`determineEntryDisplayType`): `# Setting type: Boolean` → boolean; `# Multiple values can be set …` → multi-select; `# Acceptable values:` → single select; otherwise text input. The older `ConfigLine` model also reads `# Acceptable value range: From X to Y` (with a regex that drops minus signs and decimals).
* Saving rewrites the whole file from its parsed model and drops the plugin header comment. The Thunderstore Mod Manager is built from r2modman and behaves the same.

### 1.5 BepInEx 5 configuration internals

* `ConfigFile` is an `IDictionary<ConfigDefinition, ConfigEntryBase>`. Each `ConfigEntryBase` carries `SettingType`, `DefaultValue`, `BoxedValue` and `Description` (`Description` text, `AcceptableValues` = `AcceptableValueRange<T>` or `AcceptableValueList<T>`, and `Tags`).
* Setting `BoxedValue` clamps the value, raises `SettingChanged` (per entry and per file) and, when `SaveOnConfigSet` is on (the default), rewrites the whole file from memory, orphaned entries included.
* `ConfigFile.Reload()` reads the file back and raises `SettingChanged` for each changed value and `ConfigReloaded`.
* There is no way to reload a plugin. A change takes effect right away if the mod reads `.Value` when it needs it or listens to `SettingChanged`; a mod that copies a value at start-up needs a game restart.

### 1.6 Other games

Checked when ReConfig was made game-neutral:

| What | Found |
|---|---|
| ReConfig's references | Only `mscorlib`, `System`, `System.Core`, `UnityEngine.CoreModule`, `UnityEngine.IMGUIModule`, `BepInEx` and `0Harmony`, compiled against the oldest versions supported: the .NET 3.5 reference assemblies and Unity 2018.4's reference modules (section 9, `build.ps1`). Nothing from the game, and no package assemblies (the Input System, Rewired and the legacy `Input` class are reached by reflection; `Input` is in `CoreModule` in Unity 2018.4 and in `InputLegacyModule` in Unity 6, so a compile-time reference would tie ReConfig to one side) |
| Super Battle Golf (Unity 6000.3), How to Fish (Unity 6000.4), Helltaker (Unity 2019.2), GRITS Racing demo (Unity 2017.4, .NET 3.5 runtime) | A reference check (`tools/RefCheck`): every type and member ReConfig references resolves in each game's own `Managed` folder (945 references, 0 missing) |
| Unity 2018.4 to 2022.3 | Checked first against Unity's published C# source for 2018.4 (`UnityCsReference`): `Mesh.SetIndices` with an offset and count (2019.3) was replaced with `Mesh.SetTriangles(List<int>, …)`, and `Mathf.GammaToLinearSpace` with the formula. Then `tools/RefCheck` against Unity's reference libraries for 2018.4.36, 2019.4.41, 2020.3.49, 2021.3.33 and 2022.3.62 (BepInEx's `UnityEngine.Modules` packages): every reference resolves in each |
| .NET class library | Built against Unity 6's Mono library, which also has .NET Core APIs. Three overloads that only exist in .NET Core (`string.Split(char, …)`, `string.TrimStart(char)`, `string.TrimStart()`) were replaced after a review against .NET Framework 4.7.1. A check against an older game's own Mono library (Helltaker's) then found `Stack<T>`, which older Mono keeps in `System.dll` and Unity 6's in `mscorlib`: replaced with a `List<T>`. Every reference now resolves there |
| .NET 3.5 runtime | Games on Unity 2017 (and some later ones) run Mono's .NET 3.5 profile (`mscorlib` 2.0). The first game-neutral build, compiled against Unity 6's library, didn't start in GRITS Racing's demo: 17 references were missing (`Func`/`Action` in `mscorlib`, `Stream.CopyTo`, `StringBuilder.Clear`, `ParameterInfo.HasDefaultValue`, compiler-emitted `Type ==` operators and others). ReConfig is now compiled against .NET 3.5 and Unity 2018.4, which also fixed what the compiler chose; the code drops `RegexOptions.Compiled`, `SpecialFolder.Fonts` (used by value) and an exception filter. A DLL built for .NET 3.5 runs on .NET 4.x too (BepInEx itself is built that way) |
| Rewired | Every name the Rewired layer looks up was read from two games' `Rewired_Core.dll` (one of them GRITS Racing's, an older Rewired). `Controller` has no `enabled` property, which the first version of the layer relied on; it now turns off maps (`ControllerMap.enabled`) instead |
| Golf With Your Friends, MECCHA CHAMELEON | IL2CPP and Unreal Engine respectively: not BepInEx 5 games |

## 2. Architecture

```
plugin/
  ReConfig.csproj      dotnet build project (build.ps1 does the same without the .NET SDK)
  res/                     ProggyClean.ttf, forkawesome-webfont.ttf (embedded in the DLL)
  src/
    Plugin.cs              BepInEx entry point; owns the overlay and drives it from Update/OnGUI
    Settings.cs            ReConfig's own settings (BepInEx entries)
    UI/                    a small immediate-mode GUI in the style of Dear ImGui (no Unity types)
      Fonts/               TrueTypeFont (reader), Rasterizer, FontAtlas (glyph atlas, Font, text measuring)
      Primitives.cs        Vec2, RectF, packed colours
      DrawList.cs          vertices, indices and clip rectangles; anti-aliased shapes
      Gui.cs, GuiIO.cs     frame, input state, IDs, windows, child regions, popups, tooltips, scrolling
      Layout.cs            cursor layout, SameLine, groups, text sizes
      Widgets.cs           text, buttons, checkboxes, sliders, combos, selectables, trees, splitter, colour swatch
      InputText.cs         text boxes and the key box
      Style.cs             ReShade's default style with the red accent
      Icons.cs             Fork Awesome code points
    Config/                discovery, parsing, editing and saving (no Unity types)
      ConfigCatalog.cs     every config file: live ones from plugins, the rest from disk
      ConfigSource.cs      what live and file sources share: settings, value normalisation, transactions
      FileConfigSource.cs  a .cfg file with no plugin in memory
      CfgDocument.cs       r2modman-compatible parser and line-preserving writer
      Setting.cs           one setting: metadata, value, control kind; ControlMapper (metadata → control)
      TomlText.cs          BepInEx's string escaping and number formatting
      SafeFile.cs          atomic writes and backups
    Overlay/               the screens: Home (mods + settings editor), Mods, Settings, Log, About, splash
      OverlayHost.cs       title bar and tabs, panel, splash, messages, font scaling
      HomeTab.cs           mod list, splitter and settings editor
      SettingControls.cs   the control for each setting, reset button, tooltip, context menu
      OtherTabs.cs         Mods, Settings, Log, About
      OverlayContracts.cs  what the overlay needs from the plugin (settings, platform, log)
    Platform/              Unity, BepInEx and game glue
      Discovery.cs         finds loaded plugins' ConfigFiles and BepInEx's own
      LiveConfigSource.cs  a plugin's ConfigFile in memory
      UnityRenderer.cs     draw list → Mesh, drawn in OnGUI's repaint
      ImguiInput.cs        IMGUI events → GUI input; overlay shortcut; clipboard
      Blocking/            keeping the game from reacting to input while the overlay is open:
        InputBlocker.cs        picks and runs the layers below
        SuperBattleGolfLayer.cs  the game's own input modes (by reflection)
        InputSystemLayer.cs    Input System keyboard and mouse devices (by reflection)
        LegacyInputLayer.cs    legacy Input Manager (Harmony prefixes)
        RewiredLayer.cs        Rewired keyboard and mouse maps (by reflection)
        CursorLayer.cs         the cursor (Harmony prefixes on Cursor's setters)
      FontLoader.cs        embedded fonts + a Windows fallback font
      LogCapture.cs        BepInEx log → Log tab
tests/Harness/             .NET 8 harness: config tests and PNG renders without the game
```

The GUI, the config model and the screens use no Unity types, so the test harness (`tests/Harness`) renders the real screens to PNG files and runs round-trip tests on the writer, on .NET 8 with no game. Only `Platform/` and `Plugin.cs` touch Unity and the game.

## 3. Configuration discovery and parsing

1. **Live sources:** every plugin in `Chainloader.PluginInfos` with a `Config`, BepInEx's own core config, and any other `ConfigFile` a plugin keeps in a field (found by reflection). Metadata comes straight from the entries (type, default, range, list, tags).
2. **File sources:** every `*.cfg` under `BepInEx/config` (sub-folders included) that no live source owns. The header `## Settings file was created by plugin X vY` names the mod. Metadata comes from the comments, read the way r2modman reads them, but ranges keep signs and decimals.
3. **Other files** (`.json`, `.yml`, `.yaml`, `.ini`, `.txt`) are listed under the mods; clicking one opens it in the system's editor. Their format is the mod's own, so they aren't edited in-game.
4. **Problems** are shown on the mod's row and in the log, never thrown: a missing file (deleted while the game runs), a file that can't be read (locked, no permission), a malformed line (kept as is, ignored), an unknown value type (edited as text), a value that doesn't parse (shown in red with the reason; the old value stays).

## 4. Control mapping

| Metadata (live entry, or `.cfg` comments) | Control |
|---|---|
| `bool` / `# Setting type: Boolean` | Checkbox |
| Enum, or `AcceptableValueList<T>` / `# Acceptable values:` | Combo with `<` `>` buttons |
| `[Flags]` enum / `# Multiple values can be set …` | Combo whose list has a checkbox per value |
| Integer or float with `AcceptableValueRange<T>` / `# Acceptable value range:` | Slider with `<` `>` buttons; *Ctrl+click* types a value |
| Integer with no range | Number box with `-` `+` |
| Float with no range | Number box |
| `KeyboardShortcut` | Key box: click, press the keys; Backspace clears |
| `Color` | Hex box and colour swatch with R, G, B, A sliders |
| `Vector2/3/4`, `Quaternion` | One number box per component |
| `string` | Text box |
| Orphaned entry, or a type ReConfig doesn't know | Text box of the value as written in the file |

ConfigurationManager's `ConfigurationManagerAttributes` in `Tags` are honoured where they affect editing: `Browsable = false` hides a setting, `ReadOnly` disables it, `IsAdvanced` hides it unless *Show advanced settings* is on, `Order` sorts, `DispName` renames, `ShowRangeAsPercent` shows a slider as %. Controls are never picked from setting names.

Slider steps follow ReShade: 1 for integers; for floats 1/100 of the range rounded down to a power of ten, which also sets the decimals shown and the rounding of dragged values (so files get `0.25`, not `0.2500001`).

## 5. Editing and persistence

* **Live entries:** the value is converted with BepInEx's own `TomlTypeConverter` and set through `BoxedValue`, so the mod gets `SettingChanged` and BepInEx saves the file as it always does. While a slider is being dragged the value applies live but the file is written once, on release (`SaveOnConfigSet` is held off for that file during the drag and always restored).
* **Edits made outside the game** (r2modman, a text editor) are picked up before any write and while the overlay is open: if the file on disk changed since ReConfig last read it, each value that changed on disk is applied to memory first, so saving never puts back an old value.
* **File entries:** only the value part of that one `Key = Value` line is replaced; every other line, comment, blank line, line ending and the BOM are kept. If the file changed on disk since it was read, it is read again and the edit is applied to the new text.
* **Writes** go to a temporary file in the same folder, then replace the original. Before the first change to a file in a session, a copy goes to `BepInEx/cache/ReConfig/backups/<file>.<yyyyMMdd-HHmmss>.bak` (the newest 5 per file are kept).
* **When changes apply** is shown in each setting's tooltip and after each save: *right away* (the mod listens for changes), *when the mod next reads it* (loaded, no listener; some mods need a restart), *after a restart* (the mod isn't loaded, or the description says so).

## 6. UI implementation

Unity's IMGUI was not used to draw the overlay: in Unity 6 it renders text through TextCore (soft SDF text, not ProggyClean's pixels). Only its events are used, for input. Instead:

* **Font:** a TrueType reader and anti-aliased scanline rasterizer (like stb_truetype, which ImGui uses) renders ProggyClean, Fork Awesome and, for characters ProggyClean lacks, a Windows font (Segoe UI, Arial or Tahoma) into one RGBA atlas, glyph by glyph as they're needed.
* **Drawing:** one draw list per frame (vertices, indices, clip rectangles), uploaded to a `Mesh` and drawn in `OnGUI`'s repaint with Unity's `UI/Default` shader, one draw call per clip rectangle, clipped with the viewport. Shapes are anti-aliased the way ImGui does it (a 1 px alpha fringe). The atlas texture is linear (no sRGB decoding).
* **Colours:** ImGui's colours are sRGB values and its blending expects them to land on the screen unchanged. The game renders in linear colour space, and Unity can draw OnGUI onto a surface that encodes linear values to sRGB as it writes (then colours must be converted to linear first) or onto one that stores them as written (then they must not be). The first in-game screenshot showed the second case: with conversion on, the window background came out 3/3/3 instead of 30/30/30 and the title bar 130/20/19 instead of 152/71/71, exactly the linearised values stored unencoded. `GL.sRGBWrite` doesn't tell the two apart (it reports true whatever the surface's format), so in *Auto* mode the renderer tests the surface: before the overlay's first frame (and after a resolution change) it draws two 4×4 squares of grey 128 in the screen's left corners, reads them back with `ReadPixels`, and picks *Linear* if they read about 188 (encoded) or *Gamma* if about 128. An inconclusive or failed test falls back to *Gamma*, and `Overlay.ColorSpace` can force either mode. The choice and the values read are logged and shown in the setting's tooltip. The test assumes `ReadPixels` copies the stored bytes; if an API decoded them instead, an encoding surface would read 128 and be drawn as *Gamma* (washed out), which the setting corrects.
* **Input:** read from IMGUI events (`Event.current` in `OnGUI`): mouse position on every event, buttons from MouseDown/MouseUp, the wheel from ScrollWheel (in lines, 3 per notch on Windows), keys from KeyDown/KeyUp (held keys tracked, with ImGui's repeat timing), typed text from the characters on KeyDown events, clipboard through `GUIUtility.systemCopyBuffer`. The platform sends these events in every Unity version whatever input handling the game uses, and turning off the game's input (below) doesn't affect them. A button or key pressed and released between two frames is reported as held for one frame. The overlay key matches BepInEx's `KeyboardShortcut` rules: the main key's first KeyDown (not a repeat), every listed modifier held, no other Ctrl, Shift, Alt or Windows key. While the overlay is open its `OnGUI` runs first (`GUI.depth` −1000) and uses up every input event, so other mods' IMGUI windows don't react under it. Held keys are forgotten when the game loses focus, since their releases won't arrive.
* **Behaviour:** ImGui's rules: hot/active item IDs, popups and tooltips drawn last on top, hover only for the top-most window under the cursor, scroll regions with ImGui's scrollbar, *Ctrl + mouse wheel* font scaling.
* **Docking and moving:** ReShade's panel is an ImGui dock node on the left, and ImGui undocks a window when its title bar or tab is dragged. ReConfig does the same with its one panel: a drag of more than 6 px on the empty part of the title bar or on a tab undocks it and moves it, and letting go with the mouse within 8 px of the screen's left edge docks it again (a translucent outline in the selected tab's colour shows the docked area meanwhile). Double-clicking the empty part of the title bar and the window menu toggle it too. Undocked, the panel gets ImGui's window border, a bottom-edge splitter and ImGui's resize grip in the bottom-right corner. Position and height are stored as shares of the screen, so they survive resolution changes, and they're clamped so 80 px of the title bar stays on screen horizontally and the whole panel vertically (its bottom edge stays reachable). As with the width, the values are written to the file when the drag ends, not every frame. Adding this exposed a layout bug: the space a child region could fill counted its parent's scroll range, so once the Home tab overflowed (the panel got shorter), its editor grew to fill the overflow and kept it overflowing; the available height is now ImGui's (the visible height).

## 7. Compatibility and limitations

* **Games:** any Windows x64 Unity game that BepInEx 5 can mod: Unity 2017.4 or newer on the Mono runtime, .NET 3.5 or .NET 4.x (section 1.6). IL2CPP games need BepInEx 6 and aren't supported. Built and run in Super Battle Golf 1.4.0-798 (Unity 6000.3.27f2) with BepInEx 5.4.23.5, in Helltaker (Unity 2019.2.9, legacy Input Manager) with BepInEx 5.4.23.6, in How to Fish (Unity 6000.4.4, Input System and legacy input) with BepInEx 5.4.23.5, and in GRITS Racing's demo (Unity 2017.4.40, .NET 3.5 runtime, Rewired) with BepInEx 5.4.23.6.
* **Blocking game input** (`Platform/Blocking`, setting `General.BlockGameInput`). Chosen when the overlay first opens (every plugin and package is loaded by then) and again when the setting changes. Each layer restores only what it changed, and a layer that throws is dropped and logged without affecting the others or the overlay.

  | Layer | Used when | How |
  |---|---|---|
  | Super Battle Golf | *Auto*, in that game (its `InputManager`, `InputMode.SteamOverlay` = 2048, `GameManager` and `CursorManager` are found) | Section 1.2. Replaces the three generic input layers |
  | Input System | *Auto*, the `Unity.InputSystem` assembly is loaded | `InputSystem.DisableDevice` on every enabled keyboard and mouse (and any plugged in while open); `EnableDevice` on exactly those on release. The overload is matched at run time (the second, optional parameter was added in later package versions) |
  | Legacy Input Manager | *Auto*, `Input.GetKey` doesn't throw (it throws when the game is set to Input System only) | Harmony prefixes on `Input`'s `GetKey*`, `GetButton*`, `GetMouseButton*`, `GetAxis`, `GetAxisRaw`, `anyKey`, `anyKeyDown`, `inputString` and `mouseScrollDelta`, including the internal calls they wrap (`GetKeyInt`…), so callers compiled with the wrapper inlined are caught. Patched once, on first use; the prefixes act only while blocking. `mousePosition` isn't touched |
  | Rewired | *Auto*, `Rewired.ReInput` is loaded | Once Rewired is ready: for every player in `ReInput.players.AllPlayers` (the System player included), every enabled map from `player.controllers.maps.GetAllMaps(ControllerType.Keyboard / Mouse)` gets `enabled = false`, including maps the game enables while the overlay is open; exactly those are turned back on on release. Rewired's `Controller` has no `enabled` (checked in `Rewired_Core.dll`), so maps are the switch |
  | Cursor | *Auto* and *CursorOnly* | Frees the cursor (`lockState` None, `visible` true) on open and in every `LateUpdate`. Harmony prefixes on `Cursor`'s setters (internal calls; HarmonyX patches them with a native detour) keep what the game sets while the overlay is open and apply it on release, so the cursor ends up as the game last asked. If the patch fails, the state from when the overlay opened is restored |

  Game input comes back once every key and button is released after closing (or after 0.5 s), so the key that closed the overlay isn't seen by the game; IMGUI's KeyUp events say when. Gamepads aren't blocked. Every layer has been run in a game: Helltaker (legacy, cursor), How to Fish (Input System, legacy, cursor) and GRITS Racing's demo (legacy, Rewired, cursor); see `docs/testing.md`.
* Desktop window only: with a VR mod the overlay shows on the desktop mirror, not in the headset.
* Mouse and keyboard only; no gamepad navigation.
* Settings a mod reads only at start-up need a game restart; ReConfig can't reload a plugin.
* While the overlay is open the game gets no keyboard or mouse input; the game keeps running.
* Other mods' hotkeys are blocked with the game's when they read the legacy Input Manager or the Input System. In Super Battle Golf, where the game's modes are used instead, hotkeys that mods read straight from the keyboard (e.g. LightGreen's F8–F11) still work.
* Non-`.cfg` files are opened in the system's editor, not edited in-game.
* Packaging: each game's Thunderstore community has its own BepInEx pack, so `build.ps1 -BepInExPack … -PackageLabel …` writes the same package with that community's dependency.

## 8. Documentation

`README.md` follows Richard Litt's Standard Readme (title, badges, short description, Table of Contents, Background, Install, Usage, Maintainers, Contributing, License), and is reviewed against the code after each change. `thunderstore/README.md` is the store page. `THIRD-PARTY-NOTICES.md` carries the licences for ProggyClean (MIT), Fork Awesome (SIL OFL 1.1) and the design references (ReShade, BSD-3-Clause; Dear ImGui, MIT).

## 9. Phases and verification

| Phase | Work | Verified by |
|---|---|---|
| 1 | GUI core: font, atlas, draw list, widgets, style | Harness renders a widget gallery to PNG; glyphs compared with ProggyClean at 13 px |
| 2 | Config model: parser, writer, live and file sources, mapper | Round-trip tests on every `.cfg` in the profile (and on the harness's fixtures): parse → write unchanged → byte-identical; edit one value → only that line differs; malformed and missing files; one check per control kind |
| 3 | Overlay screens | `tests/Harness render` draws Home and the splash at 1280×720 and 2560×1440. During development the other tabs were rendered too, and scripted clicks, drags, combo picks and typing were checked against the file written |
| 4 | Unity glue: renderer, input, blocking, plugin | Compiles against the game's DLLs and BepInEx with no warnings; code audit. Not verifiable without running the game: see `docs/testing.md` |
| 5 | Docs and packaging | README checked against the code; Thunderstore package built by `build.ps1` |
| 6 | Game-neutral: IMGUI input, blocking layers, build against the oldest libraries | Compiles against .NET 3.5 and Unity 2018.4's reference modules (no game assemblies) with no warnings; every reference resolves in GRITS Racing's (Unity 2017.4, .NET 3.5), Helltaker's, Super Battle Golf's and How to Fish's libraries and in Unity 2018.4–2022.3's reference libraries; Rewired names checked in two `Rewired_Core.dll` versions; harness tests and interaction tests pass. In-game: `docs/testing.md` |
| 7 | Undocking, moving and resizing the panel | Harness tests drag the title bar, a tab, the corner grip and back to the left edge, and double-click; renders checked; harness renders of every tab unchanged by the layout fix; references re-checked in every game and Unity version. In-game: `docs/testing.md` 3a–3c |

In-game checks for the first play session are in `docs/testing.md`.
