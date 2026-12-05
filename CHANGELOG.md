# Changelog

All notable changes to this project are recorded in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the
project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **Customize:** give the buttons of a profile you made your own pictures and names, to
  show them the way they look on your wheel. The builder offers it after saving, and the
  wheel card has a **Customize** link next to **Delete**.
- Profiles can carry their own icons (`icons/<symbol id>.png`) and button names
  (`labels`). See `docs/profile-format.md`.
- **Logitech G923 (Xbox) profile**, with icons drawn after the wheel's own buttons.

### Fixed

- **Steam:** Forza Horizon 6 closed by itself a few seconds after starting once the icons
  were installed. The game does not accept a UI archive of a different size, and with
  every language installed the patch made it bigger. The patch now always keeps the
  archive's size. When not every language fits, yours goes first and the app tells you
  which ones were left out (their Settings list keeps the text).
- The app refuses to install a patch that would change the size of the game's UI
  archive, instead of leaving a game that does not start.

## [0.3.0] - 2026-11-07

### Added

- **Create profile:** map a wheel yourself in a few steps by pressing each button the
  app asks for. The new profile works right away. You can then send it to the developer
  as a pre-filled GitHub issue, or copy it, and the screen shows exactly what is sent.
- The wheel list shows your connected wheel at the top, then the mapped wheels. Your
  connected wheel is selected for you; if nobody has mapped it yet, the app says so and
  offers to create its profile. **Create profile** has its own card and always maps the
  wheel connected to the PC, in the same window.
- Profiles you made on your PC can be deleted from the wheel card. The profiles that
  come with the app stay.
- The wheel lists scroll smoothly.
- Each mapping shows who made it, how many players confirmed it and the game version
  it was made on. A wheel can have several mappings, each listed in the wheel list with
  who made it.
- After installing, the app asks whether the icons match your wheel's buttons. Your
  answer opens the mapping's GitHub page, where you can vote.
- Built-in button symbols in PlayStation and Xbox style, plus shared symbols for the
  shifter (now up to 7th gear), the dial, the D-pad and extra buttons.
- A diagnostic log records what the app does and any error, so a problem can be
  investigated. It stays on your PC; attach it when you report a bug.

### Changed

- The project is now called FH6 Button Icons Fix (`fh6-button-icons-fix.exe`), because
  it will cover controllers too. Racing wheels stay its focus. Your backups and settings
  move to the new data folder on first start.
- Wheel profiles use format 2: each button names a built-in symbol, so a profile is a
  single small file with no images. Format 1 profiles are no longer read. The G29
  icons look exactly as before.
- The "New wheel" issue form is replaced by "New mapping".

## [0.2.0] - 2026-10-24

### Added

- A first-time confirmation that explains the Forza FAQ warning before the first
  install. A short reminder stays at the bottom of the window.
- A contributor guide (`CONTRIBUTING.md`) that shows how to add a wheel without
  programming, plus issue templates for new wheels and bug reports.

### Changed

- The window has a new look: a dark theme, the FH6 Wheel Icons logo and app icon, a large
  status in plain words, and one main button that changes with the situation. The game
  folder, store, version and backups are shown in a compact **Game** card.
- The main button sits in the status at the top, so it is always visible. On a wide
  window the wheel's icons fill a second column.
- The README now walks players through installing and using the app in three steps.

## [0.1.0] - 2026-10-24

### Added

- The fh6-wheel-icons launcher: pick a wheel profile, then **Apply icons** or
  **Restore**. It finds the game in the Xbox app or Steam (or a folder you pick), shows
  whether the game files are original or patched, backs up the originals, checks every
  file by SHA-256, refuses to run while the game is open and rolls back on failure.
- The patch is built from your own game files: wheel icons in gameplay and menu
  prompts, and in the Settings → Controls → Wheel list for every installed game
  language, including the D-pad.
- After a game update, **Use current files as originals** lets you apply the icons
  again.
- Wheel profile format (`profiles/<id>/profile.json` plus PNG icons), and the Logitech
  G29 profile with all 25 buttons.
- Research notes on how Forza Horizon 6 draws wheel button prompts, and a step-by-step
  guide to the patch process, from finding the game files to restoring them.
- Project foundation: README, license, agent instructions and the
  planning workflow.
