# ReConfig

[![license](https://img.shields.io/badge/license-MIT--0-blue.svg?style=flat-square)](https://github.com/lmkHenlo/ReConfig/blob/main/LICENSE)

A universal in-game config editor for BepInEx 5 Unity games, laid out and styled like ReShade's overlay, in red. Client-side: only you need it.

Version 0.1.0, made for Super Battle Golf 1.4.0-798 with BepInEx 5.4.23.5. Nothing in it is specific to the game, so it should also work in other BepInEx 5 Unity games (Unity 2017.4 or newer, Mono), and it has also been tried in Helltaker (Unity 2019.2, legacy input), How to Fish (Unity 6000.4, Input System) and GRITS Racing's demo (Unity 2017.4, Rewired), where it worked.

- **Press End** and a panel opens on the left with every installed mod's settings: the same files r2modman's *Config editor* shows, including mods you've disabled.
- **The right control for each setting**, chosen from its metadata the way r2modman does: checkboxes, sliders with `<` `>` buttons, lists, key boxes (click and press a key), colour pickers, number and text boxes. Defaults, ranges and options are shown, and a ↶ button resets a setting that isn't at its default.
- **Saved as you go.** Each change is written to the mod's config file straight away, changing only that setting's line: comments, the header and everything else stay as they were. The first change to a file each session leaves a backup.
- **Applied while you play** when the mod is loaded, through BepInEx, so mods that listen for changes update at once. Each setting's tooltip says when it takes effect (right away, when the mod next reads it, or after a restart).
- **Works with r2modman.** Edits made in r2modman or a text editor while the game runs are picked up, not overwritten.
- **ReShade's look**: the docked panel with tabs in the title bar, search, *Changed only*, *Collapse all*, the settings editor, *Reload*, ProggyClean text, and Ctrl + mouse wheel to resize. The accent colour, opacity, rounding and panel width can be changed, and the panel can be undocked by dragging its title bar, then moved and resized. Nothing from ReShade is used or shipped.

## Install

Install with r2modman or another Thunderstore mod manager. BepInEx is installed with it.

By hand: install BepInEx 5, then put `ReConfig.dll` in `BepInEx/plugins/ReConfig/`.

## Usage

| Key | What it does |
|---|---|
| **End** | Opens and closes the overlay (changeable; not Home, so it doesn't clash with ReShade). |
| **Esc** | Closes an open list or popup, then the overlay. |
| **Ctrl + mouse wheel** | Text size. |
| **Ctrl + click** a slider | Type a value. |
| **Right-click** a setting or a mod | Reset, copy, open the file, reload. |

While the overlay is open the game gets no mouse or keyboard input, like the pause menu. In Super Battle Golf this uses the game's own input modes; in other games ReConfig blocks whatever the game reads (the Input System, the legacy Input Manager or Rewired) and frees the cursor. If that misbehaves in a game, set *Block game input* to *Cursor only* on the Settings tab.

ReConfig's own settings are on its *Settings* tab and in `BepInEx/config/com.reconfig.cfg`.

## Notes

- A setting a mod only reads at start-up needs a game restart; BepInEx 5 can't reload a plugin.
- `.json`, `.yml`, `.ini` and `.txt` config files are listed and open in your editor; only `.cfg` files are edited in-game.
- Not shown in a VR headset; mouse and keyboard only.
- First release: please report anything that draws or behaves wrongly.

## Maintainers

lmkHenlo, <ps.meiisbei@gmail.com>

## Contributing

Bug reports and questions by email to <ps.meiisbei@gmail.com>, with `BepInEx/LogOutput.log` attached. Source code and releases: [github.com/lmkHenlo/ReConfig](https://github.com/lmkHenlo/ReConfig).

## License

MIT-0 © 2026 lmkHenlo. ProggyClean (MIT) and Fork Awesome (SIL OFL 1.1) are included; see `THIRD-PARTY-NOTICES.md`.
