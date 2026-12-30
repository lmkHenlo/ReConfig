# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- **License:** relicensed from MIT to MIT No Attribution (`MIT-0`).

## [0.1.0] - 2026-11-21

### Added

- In-game overlay for editing BepInEx 5 mod settings, laid out and styled like ReShade's overlay with a red accent. **End** opens and closes it; the key can be changed.
- Every config file in the active profile's `BepInEx/config`, the same files r2modman's *Config editor* shows, including those of disabled or uninstalled mods. Files that aren't `.cfg` are listed and open in your editor.
- A control for each setting chosen from its metadata, as r2modman does: checkboxes, sliders and lists with `<` `>` buttons, flag lists, key boxes, colour pickers, vector and number boxes, and text boxes. ConfigurationManager's attributes (hidden, read-only, advanced, order, display names, percentage sliders) are honoured.
- Changes saved as they are made, rewriting only the changed setting's line. Each write replaces the file in one step, and the first change to a file each session leaves a backup in `BepInEx/cache/ReConfig/backups/`.
- Changes applied while the game runs to mods that are loaded, through BepInEx. Each setting's tooltip says when a change takes effect.
- Edits made in r2modman or a text editor while the game runs are picked up and kept.
- *Home*, *Mods*, *Settings*, *Log* and *About* tabs, with search, *Changed only*, *Collapse all*, reset to default, *Reload* and right-click menus for settings and mods.
- Game input blocked while the overlay is open, using Super Battle Golf's own input modes, or in other games the Input System, the legacy Input Manager or Rewired, as the game uses them. The cursor is freed while the overlay is open. The `BlockGameInput` setting chooses `Auto`, `CursorOnly` or `Off`.
- A panel docked on the left that can be undocked by dragging its title bar or a tab, then moved, resized from its edges and corner, and docked again on the screen's left edge.
- Text size by resolution or with Ctrl + mouse wheel, and settings for the accent colour, opacity, rounding, panel size and colour space. The colour space is detected automatically by default.
- Support for Unity 2017.4 or newer on the Mono runtime (.NET 3.5 or 4.x). Tested in Super Battle Golf, Helltaker, How to Fish and GRITS Racing's demo.

[unreleased]: https://github.com/lmkHenlo/ReConfig/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/lmkHenlo/ReConfig/releases/tag/v0.1.0
