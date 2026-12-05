# Product

This document guides the scope of `fh6-button-icons-fix`. It describes the intended product.
The first public release is 0.3.0. The patch it applies is described in
[research-notes.md](research-notes.md) and
[how-it-works.md](how-it-works.md).

## Problem

Forza Horizon 6 only has button art for gamepads and a few wheels. Any other racing
wheel is treated as a generic controller:

- In-game prompts show a dark circle with a **button number** ("press 3 to…").
- Settings → Controls → Wheel lists bindings as text ("Device 1: Button 3").

The player has to remember which physical button is number 3. The game offers no way
to change this.

## Product

A small Windows tool that patches the game's UI so prompts show the real buttons of the
player's wheel.

- **Launcher:** one window with a large status card, a "Your wheel" card with the
  profile selector and its icons, and one primary action that changes with the state.
  The action sits inside the status card, so it is always visible at the top. Wide
  windows show the wheel card in a second column with every icon:
  - **Install icons** builds the patch from the player's own game files and installs it.
  - **Restore original** puts back the original files.

  A "Game" card is always visible with the game folder and **Browse…**, the store, the
  game version and the backup folder. A footer holds Help, GitHub, the version and a
  short line about the Forza FAQ. The first install asks the player to confirm
  the FAQ warning once.
- **Status:** the window shows whether the game folder is original, patched (and with
  which profile), or in an unknown state, such as after a game update.
- **Safety:**
  - The originals are backed up before the first change.
  - Every file is verified by SHA-256.
  - Nothing runs while the game is open.
  - Any failure rolls back.
- **Wheel selector:** a "Connected" section comes first with the connected wheels,
  tagged "Mapped" or "Not mapped yet": a wheel the catalog recognises shows its model
  name, an unknown one its Windows name. The mapped wheels follow: the shipped ones and
  the ones mapped on this PC. Other catalog models are never listed; the catalog only
  recognises the connected wheel. Until the player picks, the app selects the installed
  profile, else the first connected wheel. With neither, nothing is selected: the box
  shows "Pick your wheel", the status says "Connect your wheel, or pick it from the
  list" and **Install icons** is off. Dropdowns scroll by pixel.
  - A mapped wheel shows "Mapped by … · ✓ N players confirmed · game V". When it has
    several mappings, each one is its own item in the selector, with its credit on the
    right ("by @user", "made on this PC"), the official one first.
  - A profile made on this PC ends that line with **Delete**, which asks first and
    removes the profile from the PC. Its icons stay in the game until **Restore
    original**. Shipped profiles cannot be deleted.
  - A connected wheel with no mapping says "Your <wheel> isn't mapped yet" and offers
    **Create profile** as the primary action.
- **Create a profile card:** below the wheel card, "Map the wheel connected to this
  PC." with **Create profile**. It always maps the connected wheel, whatever is
  selected.
  - After an install with a mapping that has a GitHub issue, the status card asks "Do
    the icons match your wheel's buttons?". Yes and No open the issue, where the vote
    is a 👍 or 👎 reaction.
- **Profile builder:** **Create profile** switches the main window to mapping mode:
  the status, game, wheel and create-profile cards hide, and the steps take their place
  with **Cancel**, under a heading that names the wheel being mapped. The device is the
  connected wheel (a device selector appears when several are connected; with none, the
  builder asks to connect one and continues once it is). The model is the catalog model
  of that device; a mapped model gets another mapping. The steps are:
  1. the button style, only for a wheel the catalog does not know (a catalog model sets
     it);
  2. the standard buttons, D-pad included;
  3. the shifter, captured straight away like the buttons, with **No shifter** to skip
     the step;
  4. extra buttons with a symbol palette;
  5. the model name (only outside the catalog, pre-filled with the Windows name) and an
     optional credit.

  Cancel or closing the window asks before discarding recorded buttons. The builder
  reads the buttons through Windows (`Windows.Gaming.Input`, no driver). The
  profile is saved on the PC and works right away. The share screen then offers
  **Send to the developer** (a pre-filled GitHub issue) and **Copy mapping**, and shows
  exactly what is sent. New mappings reach other players in the next release; the app
  stays offline.
- **Unknown state:** if the game files match no known hash (usually after a game
  update) and carry no trace of the patch, the window offers
  **Use current files as originals**, with confirmation. If they still carry the patch,
  it asks the player to verify the game files in the Xbox app or Steam.
- **Game detection:** the Xbox app and Steam installs are found automatically; the
  player can also browse to the folder. On Steam the patched game starts (2026-12-04);
  the icons in game are not checked there yet.
- **Custom icons and names:** a profile made on the PC has a **Customize** link in the
  wheel card (next to **Delete**), and the builder offers it after saving. Its window
  lists the profile's buttons; each can get the player's own picture (a PNG) and name.
  See `docs/profile-format.md`.
- **Backups, state and builder profiles** are kept in
  `%LOCALAPPDATA%\fh6-button-icons-fix\`. Backups are grouped by game version, and
  builder profiles live in its `profiles\` folder.
- **Diagnostic log:** `logs\app.log` in the same folder records each session: the app
  and Windows versions, connected wheels, the game found and the state of its files,
  every action with its steps and result, the builder's captures, and every error with
  its details. Past 5 MB at startup it becomes `app.1.log`. It stays on the PC; the
  player attaches it to a bug report.
- **Languages:** the Settings list is patched for every game language installed when the
  patch is applied, using the game's own string tables.
- **Distribution:** a zip on GitHub Releases (`fh6-button-icons-fix-X.Y.Z-win-x64.zip`) with
  a self-contained single-file `.exe`, the `profiles/` and `symbols/` folders and
  `catalog.json`, plus
  `SHA256SUMS.txt`. No installer and no runtime to install. The exe is not code-signed,
  so Windows SmartScreen warns on first run.
  - The same zip will also be published on Nexus Mods as a manual download (decided
    2026-10-24), because FH6 players look for mods there. Mod managers such as Vortex do
    not fit: they copy ready-made files into the game, and the patch is built from each
    player's own files. GitHub stays the source of code, releases and profiles.

## Visual identity

- **Name:** "FH6 Button Icons Fix" for people (window, icon, README). The repository,
  exe, zip and data folder use `fh6-button-icons-fix`.
  - The Nexus Mods title is "Button Icons Fix – Racing Wheels". The game is already the
    context there, so the title has no "FH6".
  - Until plan 004 the project was `fh6-wheel-icons` ("FH6 Wheel Icons"). It was
    renamed while gamepads were being considered; they were dropped on 2026-11-07 (see
    Out of scope) and the name stays. The app moves an old
    `%LOCALAPPDATA%\fh6-wheel-icons` data folder to the new name on
    first start.
- **Colours:** a dark theme with a fixed graphite background that does not follow the
  system theme, and one orange accent, `#FF6B1A`, on the primary action and the status.
  No Forza Horizon pink or magenta, and no Forza or manufacturer logos.
- **Logo and app icon:** a steering wheel outline with a button disc in the accent
  colour, drawn by the project.
- **Audience:** a player who is not technical. The window speaks plain English, shows
  one obvious action, and shows the game it found (folder, store, version) in a compact
  card.

## Wheel profiles and catalog

A profile is one mapping of one wheel model:

- its id, the model name with platforms, and the button style (PlayStation or Xbox);
- the map from the game's button numbers (1-based) to the app's built-in symbols;
- the D-pad mode;
- the credit, the game version and the number of players who confirmed it.

The format is defined in [profile-format.md](profile-format.md). Profiles carry no art:
the app ships a symbol set in PlayStation and Xbox style, drawn by the project, with
shared symbols for the shifter, the dial, plus and minus, the D-pad and extras. Shipped
profiles are folders in `profiles/` next to the exe; builder profiles are in the data
folder. When a wheel has several mappings, the one with the most confirmations is the
official one.

`catalog.json` lists every known wheel model, mapped or not, with its style, its
platforms and its USB ids (VID/PID) for detection. The first content is the FH6 official
wheel list for Logitech, Thrustmaster, Fanatec, MOZA, HORI and Turtle Beach. Removable
rims are listed one by one. Contributors add models and mappings by pull request; see
[CONTRIBUTING.md](../CONTRIBUTING.md).

## Planned architecture

| Part | Responsibility |
|---|---|
| Core library | Locate the game install, back up and verify files, read and rewrite the game ZIP archives (order, CRC, 4096-byte alignment), patch the UI XAML, encode icons to `.swatchbin` (BC7), install, restore; load profiles, the symbol set and the catalog; the profile builder as a state machine and the share payload |
| WPF app | The launcher window, with the builder as its mapping mode, over Core, and the `Windows.Gaming.Input` adapter |
| Tests | xUnit tests for Core, using synthetic archives and textures, never game files |
| Profiles, symbols, catalog | Data next to the exe: one folder per mapping, the symbol art, and the wheel list |

Stack: C# / .NET 10 LTS, WPF, published as a self-contained single-file exe for
`win-x64`. Core uses BCnEncoder.NET for BC7 encoding and StbImageSharp for PNG
decoding, both managed libraries inside the exe. There is no CLI.

## Known limitations

These come from how the game's UI works and are documented in
[research-notes.md](research-notes.md):

- **One profile at a time.** The UI only sees button numbers, not the wheel model.
- **Device 1 only** in the Settings list.
- **No pedal or steering icons yet.** The game has no art for axes.
- **Slightly rough icon edges** on small menu prompts.
- **Languages installed later** are not covered until the patch is applied again.
- **Not every language fits when all are installed** (Steam). The patched UI archive
  must keep its original size, so the Settings list is patched for as many languages as
  fit, the player's own first; the app lists the ones left out after installing.
- **Game updates remove the patch.** A file verification in the Xbox app or Steam does
  too, and so does a reinstall. The player applies it again.
- **Modifying game files is against the Forza FAQ.** The tool must say so clearly.

## Out of scope

- Shipping any game file, or downloading game data.
- Changing anything other than the button prompt icons: no gameplay, controls or
  force-feedback changes.
- Platforms other than Windows; consoles are not supported.
- Gamepads (decided on 2026-11-07). Xbox pads, and generic pads in X-input mode, already
  show the game's Xbox prompts. A PlayStation pad either never reaches the game (a
  wired DualSense is not exposed to Windows.Gaming.Input) or reaches it as an Xbox pad
  through a converter such as DS4Windows, a case existing gamepad-glyph mods cover. The
  evidence is in
  [research-notes.md](research-notes.md#native-prompt-art-and-device-recognition).

## Roadmap

1. **Plan 002 — the tool.** The .NET solution, the Core patch pipeline, the launcher,
   the profile format, the G29 profile, CI, and the first release (0.1.0).
2. **Plan 003 — visual identity and user experience.** The dark orange theme, logo and
   redesigned window for non-technical players, a user-first README, and the
   contributor guide (`CONTRIBUTING.md`) with issue and PR templates.
3. **Axis icons** for throttle, brake, clutch and steering, defined per profile.
4. **Plan 004 — profile builder and wheel catalog.** The rename to FH6 Button Icons
   Fix, the built-in symbol set, profile format 2, the wheel catalog with detection,
   the builder with the share screen, credits, several mappings per wheel and the vote
   prompt (0.3.0).
   - Next: GitHub Actions that turn a mapping issue into a pull request and count the
     votes. Until then, `confirmations` is maintained by hand.

The window stays in English only; translating it is not planned. The patch covers
every installed game language on its own (see Languages above).
