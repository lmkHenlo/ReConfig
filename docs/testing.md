# ReConfig: testing

What was checked before the first release, and the checks still to do in the game.

## 1. Checked without the game

| Check | How | Result |
|---|---|---|
| Builds | Compiled with the C# compiler against a .NET 3.5 class library, Unity 2018.4's reference modules (`UnityEngine.Modules` 2018.4.36) and BepInEx 5's core (no game assemblies) | No errors, no warnings |
| `build.ps1` | Run on Windows with PowerShell 7: downloads the .NET 3.5 reference assemblies (nuget.org) and `UnityEngine.Modules` 2018.4.36 (BepInEx's feed), then builds. The DLL checked with `tools/RefCheck` | Built with no warnings; fonts embedded; the same types and members referenced as the build tested in the four games, and none missing in any game or Unity version checked |
| References exist in other games | `tools/RefCheck`: every type and member ReConfig references looked up in the `Managed` folders of Super Battle Golf, How to Fish, Helltaker and GRITS Racing's demo (.NET 3.5) | 945 references, 0 missing in each |
| Older Unity | `tools/RefCheck` against Unity's reference libraries for 2018.4.36, 2019.4.41, 2020.3.49, 2021.3.33 and 2022.3.62 (BepInEx's `UnityEngine.Modules` packages) with an older game's Mono class library (Helltaker's), and against Helltaker's whole `Managed` folder | 945 references, 0 missing in each, after replacing one 2019.3 mesh call, one Unity helper, three .NET Core-only string overloads, and `Stack<T>` (in `System.dll` on older Mono, `mscorlib` on newer) |
| Rewired names | The names the Rewired layer looks up, read from a game's `Rewired_Core.dll` | All present. Rewired's controllers have no on/off switch, so the layer turns off the keyboard and mouse maps instead |
| Config files read and written back unchanged | `tests/Harness test`: every `.cfg` in the Default profile and the fixtures parsed and written back | Byte-identical |
| One edit changes one line | Edits to a slider, a list, flags, a string with escapes, in files with CRLF, a BOM, odd spacing and a malformed line | Only the value on that line changed; BOM, endings and the bad line kept |
| File changed by someone else | The file is edited on disk between ReConfig reading and writing it | The outside edit is kept and the new value written |
| Bad values | Letters in a number, a value not in the list, a number out of range | Refused with a reason; out-of-range numbers clamped like BepInEx does |
| Missing file | The file is deleted while open | Reported on the mod's row; nothing thrown |
| Control choice | One setting of each kind (see the README's *Controls* table), including a string named like a key | Each gets its control; the name never decides |
| Backups | First change to a file | A copy in the backups folder |
| Layout and look | `tests/Harness render` at 1280×720 and 2560×1440, compared with ReShade 6 screenshots and source values | Same layout, metrics and colours, with red in place of blue |
| Interaction | Scripted clicks, slider drags, list picks and typing in the harness, checked against the file | Correct values written; a slider writes once, on release |
| Moving the panel | `tests/Harness test`: scripted drags of the title bar, a tab, the corner grip and back to the left edge, and a double-click | A click doesn't undock; the drag undocks and the panel follows the mouse; the grip resizes; the left edge and a double-click dock and undock. Renders of the undocked panel, the resized panel, the dock outline and the window menu checked by eye |

## 2. In-game checks

Unity-side code (drawing, input, blocking the game's input) can only be checked in the game. For each line, note what happened.

### Start-up

| # | Do | Expect |
|---|---|---|
| 1 | Start the game with ReConfig installed | Splash bar at the top-left for about 12 seconds: *ReConfig 0.1.0 by lmkHenlo*, *N config files to edit in-game.*, then *Press 'End' to open the configuration overlay.*. `LogOutput.log` has `ReConfig 0.1.0 loaded (drawing with UI/Default)`, a *Found N config files* line, and no errors from ReConfig. If the shader named isn't `UI/Default`, note which |
| 2 | Look at the splash bar closely | Crisp pixel text (ProggyClean), not blurry; colours match the screenshots in `tests/Harness/out` (dark grey, red accent), not washed out or too dark |
| 2a | Look for the *Overlay colours:* line in `LogOutput.log`, and hover *Colour space* on the Settings tab | It says *Gamma (automatic)* with *test read 128 / 128* (or *Linear* with about 188). A screenshot of the overlay samples: window background 30, 30, 30; title bar about 136, 26, 26 (with the default accent); slider tracks and checkbox boxes visible as 40, 40, 40 |
| 2b | Set *Colour space* to Gamma, Linear, then Auto | Gamma and Auto look the same; Linear looks much darker (that's the first screenshot's look). The setting is saved |

### Drawing

| # | Do | Expect |
|---|---|---|
| 3 | Press **End** in the main menu | Panel on the left, 35 % of the width, full height, tabs in a red title bar |
| 3a | Drag the title bar right of the tabs (or a tab) into the middle of the screen | The panel undocks, follows the mouse, gets a thin border and a grip in its bottom-right corner; the game still gets no input |
| 3b | Drag its corner grip, bottom edge and right edge; then drag it far off each side of the screen | It resizes; part of the title bar always stays on screen. Close and reopen the overlay, then restart the game: same place and size |
| 3c | Drag it back to the screen's left edge | A red outline shows the docked area while the mouse is at the edge; letting go docks it at full height. Double-clicking the title bar right of the tabs undocks and docks it |
| 4 | Scroll the settings editor | Rows are cut off cleanly at the editor's edges (clipping) |
| 5 | Open a list (e.g. a mod's enum setting) | The list draws on top of everything, inside the screen |
| 6 | Hover a setting | Tooltip with description, default and when it applies |
| 7 | Change the game's resolution or window size with the overlay open | The overlay follows; at 1440p the text is 1.5×, at 2160p 2× |
| 8 | **Ctrl + mouse wheel** over the overlay | Text size steps by 0.25; the size is kept after a restart |
| 9 | Open the game's pause menu and photo mode, then the overlay | The overlay draws over the game's UI |

### Input

| # | Do | Expect |
|---|---|---|
| 10 | With the overlay open on a hole, move the mouse, click, press WASD and Space | The cursor is free; the game doesn't aim, swing, move or open menus |
| 10a | Hover *Block game input* on the Settings tab | *Using: Super Battle Golf's input modes; cursor (freed, game's changes kept for later).* The log has the same text after *Blocking game input while the overlay is open.* |
| 10b | Scroll the settings editor with the mouse wheel, one notch at a time | The same distance per notch as before, five text lines (if it's a third of that or three times, the wheel scale is wrong: note which) |
| 11 | Close the overlay with **End**, then with **Esc** | The game gets input again; **Esc** doesn't also open the pause menu |
| 11a | Open photo mode (cursor locked), open and close the overlay | The cursor is free while open and locked again after closing |
| 12 | Open the overlay during a course load or match start | No stuck input after the load; the game's own input blocking still works |
| 13 | Open the Steam overlay (Shift+Tab) while ReConfig is open, close both in either order | Game input comes back only when both are closed |
| 14 | Click a text box, type, use Backspace, Ctrl+A, Ctrl+C / Ctrl+V, Enter | Text typed once per key, held keys repeat, clipboard works, Enter saves |
| 15 | Click a key box (e.g. *Overlay key* on Settings), press **Ctrl+F2** | Shows `F2 + LeftControl`; the new key opens the overlay; Backspace clears |
| 16 | Alt-Tab away with the overlay open and back | No stuck keys or mouse buttons |

### Other games

Run in Helltaker, How to Fish and GRITS Racing's demo so far (results below). In any other BepInEx 5 (Mono) Unity game, with ReConfig as the only change to the mod list:

| # | Do | Expect |
|---|---|---|
| G1 | Start the game | Splash bar and `ReConfig 0.1.0 loaded` in the log, no errors from ReConfig. In a game whose screen stores colours as written, the log says *Gamma (automatic)* |
| G2 | Open the overlay, hover *Block game input* | The layers that fit the game: *Input System keyboard and mouse* (newer games), *legacy Input Manager (N methods)* (most older ones), *Rewired keyboard and mouse maps* (Rewired games), and the cursor |
| G3 | With the overlay open, move, look, click and press the game's menu key | The game doesn't react; the cursor is free |
| G4 | Close with **Esc** | The game doesn't also open its pause menu |
| G5 | Change a setting of a loaded mod, and of a disabled one | Saved and applied as on Super Battle Golf (checks 17–19) |
| G6 | Set *Block game input* to *Cursor only*, then *Off* | *Cursor only*: the game reacts to keys and clicks, the cursor is free. *Off*: the game also keeps the cursor locked |

Good games to start with, one per kind of input: an Input System game on Unity 2022 or newer, a legacy-input game on Unity 2018–2021, and a Rewired game.

### Editing

| # | Do | Expect |
|---|---|---|
| 17 | LightGreen: drag *Brightness › Day* | The world brightens while dragging; `com.lightgreen.cfg` is written once, on release, with only that line changed |
| 18 | Autopilot: change *AttackPlayers* with `<` `>` | Applied (tooltip says *right away* or *when the mod next reads it*); file updated |
| 19 | A disabled mod (SBGVR): change a setting | Saved to its file; tooltip says *after a restart* |
| 20 | Change a setting in r2modman's Config editor while the game runs, then look in the overlay | The new value shows within a second or two; changing another setting in ReConfig doesn't put the old one back |
| 21 | Right-click a mod › *Reset all to default* › *Yes* | Every value at its default; ↶ buttons gone |
| 22 | Check `BepInEx/cache/ReConfig/backups` | One backup per changed file for this session |
| 23 | Restart the game | Every change from this session is still there, in-game and in r2modman |

### Performance

| # | Do | Expect |
|---|---|---|
| 24 | Play a hole with the overlay closed | No change in frame time (the overlay draws nothing when closed) |
| 25 | Keep the overlay open while the match runs | No visible stutter; frame time within a fraction of a millisecond of closed |

## 3. Results

### 2026-11-20, Super Battle Golf 1.4.0-798, BepInEx 5.4.23.5, 2560×1440 (version 0.1.0)

From one screenshot of the Home tab during a match:

| # | Result |
|---|---|
| 1 | Overlay opened over the game; mods listed with versions, loaded and not-loaded mods told apart; a LightGreen change saved and applied (*Saved com.lightgreen.cfg and applied to LightGreen.*) |
| 2 | **Failed.** Text crisp, layout as rendered by the harness, but every colour far too dark: window background 3, 3, 3 (should be 30), frames 5, 5, 5 (should be 40), title bar 130, 20, 19 (should be about 152, 71, 71 with that version's accent, 240, 100, 100). Slider tracks, checkbox boxes and the combo frame were invisible. Cause: colours converted to linear for a surface that doesn't encode them back (see `docs/design.md`, *Colours*). Fixed by the colour-space test and `Overlay.ColorSpace`; checks 2a and 2b to be done |
| — | Day and Night (LightGreen) at 1.00 had their grabs at different places: correct, as their ranges differ (0.5–1.5 and 0.25–1.5), so 1.00 is at 50 % and 60 %. Hard to see because the slider tracks were invisible (check 2) |

The rest of the checks were done later (see *Release check* at the end).

### 2026-11-20, same setup, colour-space fix

| # | Result |
|---|---|
| 2 | **Fixed.** Window background 30, 30, 30, frames 40, 40, 40, title bar 152, 71, 71, buttons 122, 61, 61: exactly the style's values (Gamma output). Slider tracks, checkboxes and descriptions visible |
| — | The accent looked less vivid than before. The colours were right; the first red (240, 100, 100, ReShade's blue with only the hue changed) blends to a dull salmon at the style's alphas, and the too-dark rendering had made it look deeper. Default accent changed to 213, 23, 23, chosen to match how the accents looked in the first screenshot (buttons 111, 27, 27; title bar 136, 26, 26; slider grabs 174, 25, 25), with the old red kept as *Soft red* |

### 2026-11-20, game-neutral build

Input now comes from IMGUI events and game input is blocked through layers (section *Other games*). The default overlay key is now End (Home is ReShade's); an existing `com.reconfig.cfg` keeps its saved key. In Super Battle Golf, checks 1, 3, 10–16 need redoing, plus 10a, 10b and 11a; the rest of the in-game checks are unaffected.

### 2026-11-20, Helltaker (Unity 2019.2.9, BepInEx 5.4.23.6), game-neutral build

From `LogOutput.log` (ReConfig the only plugin):

| # | Result |
|---|---|
| G1 | Loaded, drawing with `UI/Default`; 2 config files found; colours *Gamma* (the game renders in gamma space). No errors |
| G2 | Layers chosen: legacy Input Manager and cursor (no Input System, no Rewired), as expected. The log line was written before the layers engaged, so it showed *0 methods* and *freed every frame* before patching; it is now written after the first engage. No patch warnings were logged |

From playing (same build, before the log-line change):

| # | Result |
|---|---|
| G3 | The game ignored keys and clicks while the overlay was open; the cursor was free while open and back to normal after closing |
| G4 | Closing with **Esc** didn't open Helltaker's pause menu |
| 10b, 14 | Mouse wheel scrolled a comfortable amount (so IMGUI's 3 lines per notch holds here); typing worked |
| — | The **End** key opened and closed the overlay |

### 2026-11-20, Super Battle Golf 1.4.0-798 (BepInEx 5.4.23.5), game-neutral build

With LightGreen, LobbyEOS, SliderSens and VCTextLobby loaded. Checks 1, 3, 10–16, 10a, 10b and 11a passed.

| # | Result |
|---|---|
| 2a | *Overlay colours: Gamma (automatic) … test read 128 / 128 for 128*: the screen test picked Gamma on its own, matching what the first screenshot showed |
| 10a | Layers chosen: Super Battle Golf's input modes and the cursor (the generic input layers aren't used in this game) |
| — | 8 config files and 2 other files found (LightGreen's `.json` files) |

### 2026-11-20, How to Fish 1.1.3 (Unity 6000.4.4, BepInEx 5.4.23.5), game-neutral build

ReConfig the only plugin.

| # | Result |
|---|---|
| G1 | Loaded, drawing with `UI/Default`; colours *Gamma (automatic)*, test read 128 / 128 |
| G2 | Layers chosen: Input System keyboard and mouse, legacy Input Manager (the game has both input handlers on) and the cursor. The log line predates the change that writes it after the layers engage |
| G3 | No game input while the overlay was open |
| — | The log has seven *Joystick connected ("Controller (XBOX 360 For Windows)")* lines from Unity after ReConfig's. Not caused by ReConfig: a run in which the overlay was never opened (no input blocked) logged the same seven lines |

### 2026-11-20, GRITS Racing demo (Unity 2017.4.40, .NET 3.5 runtime, BepInEx 5.4.23.6, Rewired)

First try, with the build compiled against Unity 6's .NET library:

| # | Result |
|---|---|
| G1 | **Failed.** The log stops after *Loading [ReConfig 0.1.0]*: ReConfig never started. The game runs Mono's .NET 3.5 profile (*CLR runtime version: 2.0.50727*), and `tools/RefCheck` against its `Managed` folder found 17 references missing. Fixed by compiling against .NET 3.5 and Unity 2018.4 (`docs/design.md`, section 1.6); the new build resolves every reference there, and in every other game and Unity version checked. To be run again |

Second try, with the build compiled against .NET 3.5 and Unity 2018.4:

| # | Result |
|---|---|
| G1 | Started on the .NET 3.5 runtime: *ReConfig 0.1.0 loaded (drawing with UI/Default)*, 2 config files found, colours *Gamma* (the game renders in gamma space). No errors |
| G2 | *Using: legacy Input Manager (24 methods); Rewired keyboard and mouse maps; cursor (freed, game's changes kept for later).* All three layers engaged: the legacy patches (24 methods) and the cursor patch applied on Mono's .NET 3.5 runtime, and the Rewired layer found Rewired |
| G3 | With the overlay open, the car and the menus ignored keys and clicks |
| G4 | Closing with **Esc** didn't open the game's pause menu; afterwards the car responded normally. The Rewired layer (keyboard and mouse maps turned off and back on) works |

### 2026-11-21, moving and docking the panel

Checks 3a–3c passed: the panel undocks and follows the title bar or a tab, resizes from its edges and corner, stays reachable when dragged off screen, keeps its place and size after reopening and restarting, and docks again on the left edge and by double-click.

### 2026-11-21, release check (version 0.1.0)

Every remaining in-game check passed: 2b, 4–9 (drawing), 17–23 (editing, including the once-on-release write in 17 and r2modman edits while the game runs in 20), 24–25 (performance), and G5–G6 in another game. With the earlier results, every check in section 2 has now passed.
