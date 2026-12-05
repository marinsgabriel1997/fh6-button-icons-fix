# Research notes

Living log of what we learned about how Forza Horizon 6 draws wheel button prompts, what
we changed, and what was validated in game. It exists so that no finding is lost; the
contributor guide (`CONTRIBUTING.md`) and the tool design are derived from it.

All findings refer to the Microsoft Store / Xbox app build **3.461.691.0** (from
`Content/appxmanifest.xml`), tested with a Logitech G29 on a pt-BR game install. The
Steam build is expected to use the same `media/...` layout but has not been tested.

## The problem

FH6 has no icon set for most racing wheels. A wheel it does not recognise is treated as
a generic `RawGameController`, so every prompt shows a dark circle with the **button
number** on top (for example "3"), and Settings → Controls → Wheel lists bindings as text
("Dispositivo 1: Botão 3" / "Device 1: Button 3"). The goal is to show the real button
symbol (✕, ○, L1, …) instead.

## Game files involved

Paths are relative to the game's `Content` folder.

| File | Contents | Changed by us |
|---|---|---|
| `media/UI.zip` | XAML for the whole UI (455 entries, ForzaUI engine) | 3 XAML entries |
| `media/UI/Textures/Data_Bound/WheelIcons.zip` | Raw-controller prompt textures, normal resolution | Yes |
| `media/UI/Textures/HiRes/Data_Bound/WheelIcons.zip` | Same textures, high resolution | Yes |
| `media/UI/Textures/Data_Bound/ControllerIcons.zip` | Gamepad textures (D-pad, sticks, …) | No, only referenced |
| `media/stripped/stringtables/<LANG>.zip` | Localised strings (`.str`) | No, only read |

Changed entries inside `media/UI.zip`:

| Entry | Purpose |
|---|---|
| `Resources/Anthem/Global_DefaultStyles.xaml` | Prompt style: swaps the number for an icon (gameplay and menus) |
| `Resources/Anthem/Global_Textures.xaml` | Declares the icon `ImageSource` resources |
| `Scenes/Anthem/A_InputOptions.xaml` | Settings → Controls → Wheel remap list |

The other 452 entries of `UI.zip` stay byte-identical. `forzahorizon6.exe` cannot be read
(permission denied), so all research was done on the data files.

## Install detection

Findings from 2026-10-24, used by the tool's game detection.

- **Xbox app:** each drive with an Xbox games folder has a hidden `<drive>\.GamingRoot`
  file: the ASCII magic `RGBX`, a `u32` count, then that many NUL-terminated UTF-16LE
  folder paths relative to the drive root. Here: `D:\.GamingRoot` holds one path,
  `JOGOS\MICROSOFT`. Each game is a subfolder (`Forza Horizon 6`) with a `Content`
  folder that holds `forzahorizon6.exe` and `media\`.
- **Version:** `Content\appxmanifest.xml`, `Identity` element: `Name="Microsoft.ForteBaseGame"`,
  `Version="3.461.691.0"`. `MicrosoftGame.Config` has the same version. The exe has no
  readable version information.
- **Steam** (seen on 2026-12-04, build 498592, app id 2483190): libraries are listed as
  `"path"` values in `<Steam>\steamapps\libraryfolders.vdf`; the game is in
  `<library>\steamapps\common\ForzaHorizon6`, with `forzahorizon6.exe` and `media\`
  directly in it (no `Content` folder).
  - There is no `appxmanifest.xml`, so the tool reports the version as `unknown`.
    `MicrosoftGame.Config` is there and has a version.
  - The language Steam uses for the game is in
    `<library>\steamapps\appmanifest_2483190.acf`, `UserConfig` → `language`
    (`english`, `brazilian`, ...).
  - See [Steam build](#steam-build-2026-12-04) for what differs when patching.

## How prompts are drawn

### Gameplay and menu prompts

The style `A_Style_ControllerButtonControl_ControllerInputIcon` in
`Global_DefaultStyles.xaml` renders a `ControllerButtonControl`. For raw controllers it
draws a background image plus an `FZTextBlock` bound to `RawControllerForegroundText`.
That text is the **1-based** button number (the game's input profile XML is 0-based).

Our patch adds to that style:

- One `MultiDataTrigger` per button and size: `InputDeviceType == RawGameController`
  **and** `RawControllerForegroundText == N` → `ImageSource = {StaticResource
  G29_All_Button{N}}` (and `_Large` for the large layout).
- The device condition compares `InputDeviceType` with
  `{x:Static local:XAMLInputDeviceType.RawGameController}`. The `_Large` trigger also
  requires `UseLargeIcon == True`.
- A nested style on the number text block that sets its colour to `#00000000`
  (transparent) for the same buttons, so only the icon is visible.

`Global_Textures.xaml` gets one resource per button and size:

```xml
<ImageSource x:Key="G29_All_ButtonN">/ForzaUI;component/Textures/Data_Bound/WheelIcons/Medium/Wheel_Controller_N.png</ImageSource>
```

The `.png` in the URI is virtual: the engine resolves it to `Wheel_Controller_N.swatchbin`
inside `WheelIcons.zip`. Revisions 2–5 point both sizes to the `Medium/` texture; this makes menu prompts alias (see Open issues), and size test 2 moves small prompts back to the root entry.

**Limitation:** triggers only see the button number, not the device's VID/PID, so the
game cannot tell two wheel models apart. Only one wheel profile can be active at a time.

### Settings → Controls → Wheel list

The rows come from the `DataTemplate DataType="{x:Type local:CPInputCommand}"` in
`Scenes/Anthem/A_InputOptions.xaml`. The bound text is in
`<local:FZTextBlock x:Name="RemapButtonValueText" Text="{Binding Value}">`. Useful
bindings on the row: `Name`, `Value`, `ValueScreenReader`, `IsRemapped`,
`IsRequiredForWheel`, and, via `ElementName=PART_GroupList`,
`SelectedItem.DataSource.IsWheelDataSource` (true on the Wheel tab).

`Value` is a localised string assembled from `InputUINames.str`:

| Key | EN | pt-BR |
|---|---|---|
| Device | `Device {0}: {1}` | `Dispositivo {0}: {1}` |
| Button | `Button {0}` | `Botão {0}` |
| Axis | `Axis {0}` | `Eixo {0}` |
| POV switch | `Switch {0} {1}` | `Trocar {0} {1}` |
| Directions | `Up`, `Down`, `Left`, `Right`, `Up Left`, … | `Para Cima`, `Para Baixo`, `Esquerda`, `Direita`, `Para Cima e Esquerda`, … |

Our patch adds:

1. An `FZMaterial` named `G29RemapIcon` (36×36, collapsed by default) just before
   `RemapButtonValueText`.
2. A `StringSubstitutionConverter` with key `G29_AsciiFold` that replaces `ã` with `a`.
   It is declared right before the `DataTemplate`, in the same resource dictionary.
3. One `MultiDataTrigger` per known string. The conditions are
   `IsWheelDataSource == True` and `{Binding Value, Converter={StaticResource
   G29_AsciiFold}}` equal to an ASCII string. The setters set the icon's `ImageSource`,
   show the icon, and collapse the text.
   - Buttons 1–25: `Dispositivo 1: Botao N` and `Device 1: Button N`.
   - D-pad (POV switch 1): `Dispositivo 1: Trocar 1 Para Cima|Para Baixo|Esquerda|Direita`
     and `Device 1: Switch 1 Up|Down|Left|Right`. These reuse the game's own
     `A_BitmapImage_ControllerButton_DPad{Up,Down,Left,Right}_Large` icons.

Only **Device 1** is matched on purpose. A button on another device, such as separate
pedals or a shifter, would otherwise show a G29 icon that does not belong to it.

## String tables

Findings from 2026-10-24, used to build the Settings list texts for every installed
language.

- Each language is `media/stripped/stringtables/<LANG>.zip` (24 codes: `BR`, `CHS`,
  `CHT`, `CZ`, `DE`, `DK`, `EL`, `EN`, `ES`, `FI`, `FR`, `GB`, `HU`, `IT`, `JP`, `KO`,
  `MX`, `NL`, `NO`, `PL`, `PT`, `RU`, `SV`, `TR`).
- Only installed languages have content. On the test install only `BR.zip` and `EN.zip`
  have data; the other 22 are 0-byte files.
- The texts of the Settings list are in `InputUINames.str`, a binary file with this
  layout (little-endian):

  | Offset | Content |
  |---|---|
  | 0 | `u16` name length, then the table name (`InputUINames`), NUL-padded |
  | 130 | `u16` version (`2`), `u32` 140, `u32` end of the values section, two `u32` sizes, `u32` count |
  | 152 | `count` × (`u32` hash, `u32` offset), then NUL-terminated UTF-8 strings; offsets are relative to the end of the pair table |
  | end of values | `u32`, `u32`, `u32` count, then a key-names table with the same hashes and the same layout |

- Matching hashes between the two tables gives key name → localised text. Keys used for
  the Settings list:

  | Key | EN | pt-BR |
  |---|---|---|
  | `IDS_Device` | `Device {0}: {1}` | `Dispositivo {0}: {1}` |
  | `IDS_InputTypeButton` | `Button {0}` | `Botão {0}` |
  | `IDS_InputTypeSwitch` | `Switch {0} {1}` | `Trocar {0} {1}` |
  | `IDS_Up` / `IDS_InputDirection_Forward` | `Up` | `Para Cima` |
  | `IDS_Down` / `IDS_InputDirection_Backward` | `Down` | `Para Baixo` |
  | `IDS_Left` / `IDS_InputDirection_Left` | `Left` | `Esquerda` |
  | `IDS_Right` / `IDS_InputDirection_Right` | `Right` | `Direita` |

  Which of the two direction keys the switch text uses is unknown. Their texts are the
  same in EN and pt-BR, so the tool generates both and removes duplicates.

## ForzaUI engine facts (verified)

- **The game's XAML is plain ASCII.** None of the 386 game XAML files contains a
  non-ASCII byte or a BOM. Patched XAML must also stay ASCII; use `&#x..;` character
  references where needed, as the game does.
- **Supported in templates:** `MultiDataTrigger`, `ElementName` bindings, string-valued
  `DataTrigger`s, `TargetName` setters, and the game's own converters.
  - The converters are `StringSubstitutionConverter`, `MappingConverter`,
    `CompareConverter`, `StringVisConverter`, `MultiConverter`,
    `StringFormatConverter` and `IsANumberConverter`.
  - The `{Loc File.IDS_...}` markup extension is also available.
- **A local value beats a trigger setter.** A `Text="{Binding ...}"` set on the element
  cannot be overridden by a template trigger. Add a new element or restyle the element
  itself instead.
- **Accented text never matches in a trigger value** (see the diagnostic rounds below).
  Fold the bound value to ASCII with `StringSubstitutionConverter` and compare against
  ASCII.

## Diagnostic rounds for the Settings list

Each round was a build of `A_InputOptions.xaml` with colour-only test triggers, installed
and checked on the pt-BR Wheel tab.

| Round | Test | Result |
|---|---|---|
| Rev 4 | Trigger `Value == "Dispositivo 1: Botão N"` written as raw UTF-8 | No icons anywhere |
| 1 | Icon element; `Value` compare on an axis row; `Name` compare; raw UTF-8 `Botão` compare | Icon element, `IsWheelDataSource` and ASCII compares work; `Botão` never matched |
| 2 | `Botão` as `&#227;` and as NFD `a&#771;` | Neither matched; ASCII "Eixo 3" control matched |
| 3 | `Botão` as the UTF-8 bytes read as Latin-1 (`&#xC3;&#xA3;`) | No match |
| 4 | `StringSubstitutionConverter` folding `ã`→`a`, then ASCII compare | **Works.** Button 3 turned red and button 6 showed the L1 icon. A `Name` compare with `&#xE7;&#xE3;` ("Direção") also matched |

Round 4 shows the converter path works. It also shows that accented compares work on
`Name`, so the failure is specific to how `Value` is built at runtime. The exact cause
is unknown; the fold sidesteps it.

## Textures

- Format: `.swatchbin`, a 140-byte `burG` header followed directly by the pixel data.
  The data is BC7 (format id 9 at offset 116), 16 bytes per 4×4 block, a single mip
  level. No UI texture in the game has mipmaps (survey of the `HiRes/Data_Bound`
  archives).
- Header fields (little-endian `u32`) that depend on the texture size; everything else
  is identical across the 25, 50 and 100 px originals:

  | Offset | Meaning |
  |---|---|
  | 12 | File size (`140 + payload`) |
  | 36, 40, 128 | Payload size |
  | 76, 80 | Width, height |
  | 84 | Mip count (`1`) |

- The game ships BC7 UI textures in many sizes (16×16 up to 512×512, and full-screen
  images up to 3840×2160), so the size is read from the header and is not fixed per
  slot.
- Encoding:
  - Source art is drawn at 400×400 RGBA with Pillow.
  - It is resized ("contain") to the template size and encoded with Microsoft
    `texconv.exe` (May 2026 release, SHA-256
    `dcfdec10244e02cf5037fba089c55fb7e1326b1c8181742d77d15fa5cb5eef06`).
  - The result is written into the header of `Wheel_Controller_1.swatchbin`, used as a
    template.
  - No colour conversion happens. Decoding `Medium/Wheel_Controller_2` from the
    validated build gives the same RGBA as the source PNG (disc `30,30,35,255`), with
    transparent corners `0,0,0,0`.
- The tool reads the texture sizes from each original archive. The normal-resolution
  `Data_Bound` archive uses 25 px (root) and 50 px (`Medium/`); the legacy builds used
  50/100 px in both archives. The HiRes archive is 50/100 px in both cases.
- Original slots: `Wheel_Controller_1`–`16` and `Raw_Controller_Button_Background`, each
  in a root and a `Medium/` variant (34 entries). We add slots 17–25 (52 entries).

| Archive | Root size | `Medium/` size |
|---|---|---|
| `Data_Bound/WheelIcons.zip` | 25×25 | 50×50 |
| `HiRes/Data_Bound/WheelIcons.zip` | 50×50 | 100×100 |

### ZIP rewriting rules

The archives are rewritten with `write_replaced_zip(..., zip_style='preserve')` from
[sfthiago/forza-horizon-icon-tools](https://github.com/sfthiago/forza-horizon-icon-tools)
(MIT, commit `291230b`). Every build checks the following:

- Original entry order is preserved; new entries are appended at the end.
- Every CRC is valid (`testzip()`).
- Every entry's data starts on a **4096-byte boundary**.
- Only the intended entries differ from the original.

## G29 button map

Numbers as shown by the game (1-based).

| # | Button | # | Button | # | Button |
|---|---|---|---|---|---|
| 1 | ✕ Cross | 10 | OPTIONS | 19 | Shifter reverse (R) |
| 2 | □ Square | 11 | R3 | 20 | + (plus) |
| 3 | ○ Circle | 12 | L3 | 21 | − (minus) |
| 4 | △ Triangle | 13 | Shifter 1st | 22 | Dial clockwise |
| 5 | R1 (right paddle) | 14 | Shifter 2nd | 23 | Dial counter-clockwise |
| 6 | L1 (left paddle) | 15 | Shifter 3rd | 24 | Dial press (Enter) |
| 7 | R2 | 16 | Shifter 4th | 25 | PS |
| 8 | L2 | 17 | Shifter 5th | | |
| 9 | SHARE | 18 | Shifter 6th | | |

Other inputs on the pt-BR install: steering = Axis 1, throttle = Axis 3, brake = Axis 4.
The clutch axis number has not been recorded yet. The D-pad is POV switch 1.

### Windows.Gaming.Input numbering (2026-10-24)

`tools/button-probe` (plan 004) read the G29 through `Windows.Gaming.Input.RawGameController`.

- Device: "Logitech G29", VID `046D`, PID `C24F`, 25 buttons, 1 switch, 4 axes.
- Button index + 1 matches the game's number for all 25 buttons (user round, 2026-10-24).
  The builder can therefore read numbers through Windows with no driver.
- Moving the shifter can briefly report a neighbouring gear (13 → 15 → 13 within
  ~0.3 s), and the dial can report the same step twice. The builder must not take the
  first raw "down" blindly; it waits until the input is stable.
- Not checked yet: the D-pad as switch 1, and whether input arrives while the window
  has no focus. Both are covered by the builder check in the plan 004 Milestone.
- Builder read rate (2026-11-07, user round with a diagnostic build). A normal press on
  the G29 lasts about 100–270 ms. The builder read the wheel on a WPF `DispatcherTimer`
  at the default Background priority. After about ten presses, WPF deferred the ticks
  because input was pending, and the reads fell from ~25 ms apart to 200–900 ms apart,
  so quick presses were lost and only held presses were taken. The UI thread was idle
  (about 2 ms of work per second), `GetCurrentReading` took under 0.1 ms, and the effect
  did not depend on window focus. Synthetic presses did not reproduce it. At Normal
  priority the reads stayed ~25 ms apart for the whole mapping, and every button was
  taken on the first press. In the first user round with the log (test build, Normal
  priority), three gaps of ~170 ms showed up in a whole Buttons step and no press was
  lost. The builder logs a warning for any gap over 100 ms.
- Builder without window focus (2026-11-07, user round, G29): the buttons are still
  captured, but the D-pad directions are not, because the active window takes them.
  Mapping needs the app window in focus for the D-pad.
- The D-pad passes through a diagonal on its way to and from a direction (Right →
  Up-Right → Right). The builder reads a diagonal as "no direction", so a sloppy press
  can count as two presses of the same direction. The second one shows the "already
  mapped" message and needs no action.

## Validation status

| Area | Status | Date |
|---|---|---|
| Gameplay and menu prompts, buttons 1–25 | Validated: all icons swapped | 2026-10-23 |
| Physical mapping of all 25 buttons | Validated by pressing each button | 2026-10-24 |
| Settings → Controls → Wheel, buttons 1–25 | Validated | 2026-10-24 |
| Settings → Controls → Wheel, D-pad | Installed (revision 5) | 2026-10-24 |
| English game language | Strings added, not tested in game | — |
| Other languages | Generated from the string tables by the tool (plan 002), not tested | — |
| Steam build | The patched game starts and keeps running once `UI.zip` keeps its original size (see [Steam build](#steam-build-2026-12-04)). Icons in prompts and in the Settings list not yet checked in game | 2026-12-04 |
| Tool 0.1.0-test-002 on a copy of the original files | ZIP rules, 3 changed XAML entries, 58 Settings triggers (BR + EN), textures decoded within 1.5/255 of the profile PNGs; Apply/Restore round trip byte-identical | 2026-10-24 |
| Tool 0.1.0-test-002 in game | Validated by the user: Apply, icons in prompts and in the Settings list, Restore | 2026-10-24 |
| Tool 0.2.0-test-003 | New window only; patch unchanged. Smoke test on the fake install passes; Install and Restore validated by the user in game | 2026-10-24 |
| Windows.Gaming.Input numbering on the G29, buttons 1–25 | Validated with `tools/button-probe`: index + 1 = game number | 2026-10-24 |
| Tool 0.3.0-test-004 | Symbol-based G29 profile gives byte-identical icon PNGs to 0.2.0 (test); window and builder start with the G29 detected. Builder capture, install and migration pending the Milestone | 2026-10-24 |
| Tool 0.3.0-test-004, agent checks on the real install (3.483.970.0) | The 0.2.0 and 0.3.0 `PatchBuilder` give byte-identical G29 files from the same originals, equal to the installed ones. Restore returns the three original hashes; re-applying returns the same patched hashes. The data folder was migrated by the user's first run | 2026-11-06 |
| Tool 0.3.0-test-004, builder profile `teste-hehe` (18 buttons, no shifter) on 3.483.970.0 | Installed through Core: only the 3 XAML entries change in `UI.zip`; each `WheelIcons.zip` replaces buttons 1–12 and appends 20–25 (root and `Medium/`), leaving 13–19 alone. Alignment and CRCs valid (Core and the framework ZIP reader). In-game check pending | 2026-11-06 |

### Game updates seen

| Version | Seen on | Effect on the three files |
|---|---|---|
| 3.461.691.0 | 2026-10-23 | Research build. `UI.zip` `566f920b…` |
| 3.479.874.0 | by 2026-11-02 | `UI.zip` changed to `b560b7b1…` and the patch was removed; both `WheelIcons.zip` unchanged. The tool rebuilt the patch from the new `UI.zip` |
| 3.483.970.0 | 2026-11-05 | None of the three files changed, so the patch stayed installed and the install record kept version 3.479.874.0 with valid hashes |

Status is decided by the file hashes, not by the manifest version, so an update that does
not touch the three files leaves the patch working.

## Steam build (2026-12-04)

First tests on a Steam install: build 498592, all 24 languages installed, Logitech G923
(Xbox version, 16 mapped buttons, D-pad as POV), Windows and Steam both in English.

- **Finding: the game quits at startup when `UI.zip` changes size.** With tool 0.3.0 the
  patched game exited by itself 12–30 s after launch, with exit code 0 and no crash
  report (three launches by the user, then reproduced). Steam's `gameprocess_log.txt`
  shows the start and the exit of each launch.
- **Cause.** On Steam every language's string table has content, so the Settings
  texts are generated for 24 languages instead of the 2 of the research install.
  `Scenes/Anthem/A_InputOptions.xaml` grew from 32 KB to 303 KB and its compressed size
  from 4,424 to 10,599 bytes. The entry no longer fit in the two 4096-byte blocks it had,
  every later entry moved down one block and the archive grew by 4,096 bytes.
- **How it was isolated** (each line is one launch; "runs" means still running after
  60–75 s, when the test closed the game):

  | `UI.zip` | Size | Result |
  |---|---|---|
  | Original, with both patched `WheelIcons.zip` | 2,535,012 | Runs |
  | Only `Global_Textures.xaml` patched | 2,535,012 | Runs |
  | `Global_Textures.xaml` and `Global_DefaultStyles.xaml` patched | 2,535,012 | Runs |
  | All three, Settings texts for EN + BR | 2,535,012 | Runs |
  | All three, 14 Latin-script languages (217 triggers, 162 KB XAML) | 2,535,012 | Runs |
  | All three, EN CZ PL HU TR | 2,535,012 | Runs |
  | All three, EN EL RU JP KO CHS CHT (174 substitutions) | 2,535,012 | Runs |
  | All three, 18 languages (297 triggers) | 2,539,108 | Quits |
  | All three, 11 languages (202 substitutions) | 2,539,108 | Quits |
  | All three, 24 languages (tool 0.3.0) | 2,539,108 | Quits |
  | Original entries untouched, one small entry appended | 2,537,268 | Quits |

  - The language, the script, the number of triggers and the number of substitutions do
    not matter; the archive size does. Even an untouched archive with one extra entry
    makes the game quit.
  - Not known: whether the game checks the file size itself or the position of the
    central directory, and whether the Xbox app build has the same check. On the research
    install the patch never outgrew the entry's blocks, so it would not have shown.
  - Both `WheelIcons.zip` change size (new entries are appended) and the game still
    starts. Whether the appended textures (buttons 17 and up) show in game on Steam is
    not checked yet.
- **Rule adopted.** The patched `UI.zip` must have the original size and every entry's
  data at its original offset (`AlignedZip.HasSameLayout`). A replaced entry has to fit
  in the blocks its original had.
  - The Settings texts are added one language at a time while the archive keeps its
    layout: first the language Steam has for the game, then the Windows display language,
    then English, then the others. Languages that do not fit are reported after the
    install ("no room left in the game's UI archive"); their Settings list keeps the text.
  - With the G923 profile (16 buttons) 14 of the 24 languages fit. More buttons leave
    room for fewer languages.
  - If not even one language fits, the install is refused before any file is touched.
- **Result.** Tool 0.4.0-test-g923, G923 profile with its own icons, installed through
  Core: `UI.zip` 2,535,012 bytes, the game runs (90 s, then closed by the test).
- **In game (2026-12-04, contributor's screenshot, tool 0.4.0-test-005, English).**
  **Settings → Controls → Wheel** shows the G923 profile's own icons for buttons 1, 4,
  5, 6, 7, 8 and 9 (A, Y, both paddles, Menu, View, RSB); the picture is
  `docs/images/in-game-custom-icons.png`. So the Settings-list triggers and the replaced
  textures work on the Steam build, with custom per-profile art.
  - The icons' white edge blends into the list's white rows, as intended; it is meant
    for dark backgrounds.
  - The LB/RB lettering inside the paddle shapes is barely readable at this size; the
    shape identifies the button.
  - Not seen yet on Steam: prompts during play, the selected (dark) row, and the
    appended textures of buttons 19–23.
- **Open:** a more compact way to match the Settings texts (for example one
  substitution per language that reduces the text to the button number) would let every
  language fit. Not tried.

## Prompt sharpness (accepted limitation)

**Decision (2026-10-24).** Small menu prompts keep a slightly rough edge, and the user
accepted this as a known limitation. Every option below was tested in game.

The final setup:

- Small prompts (menu bottom bar) use the root texture at **50 px**, the game's own
  size, pre-scaled with Lanczos.
- Large prompts and the Settings list use the `Medium/` texture at **100 px**.
- The art has **no outer ring**: a plain dark disc with the symbol.

Even a plain disc with no thin lines shows a slightly irregular edge at about 35–40 px on
screen. The remaining roughness therefore comes from how the engine draws small textures
(no mipmaps, simple sampling), not from the art or the texture size.

How we got there:

- **Starting point.** The circle edge, a thin light ring on a dark disc, looked aliased
  in the menu bottom bar. The Settings list looked sharp.
  - **Size test 1 (2026-10-24, `outputs/teste-tamanho-icones`).** `Medium/` entries 1–4
    were 256×256, 5–8 were 160×160, and the rest stayed at 100×100.
    - Result: the engine **loads textures of any size**; the header rewrite works.
    - The bottom-bar icons were still jagged, if anything worse at 256 px. The cause is
      minification without mipmaps: a 256 px texture drawn at about 40 px skips texels.
  - **Root cause.** The style `A_Style_ControllerButtonControl_ControllerInputIcon`
    picks the small resource by default and the `_Large` one only when
    `UseLargeIcon=True`.
    - `UseLargeIcon=True` is used by HUD prompts such as `HUDPressButtonControl`,
      `HUDActivationControl` and `HUDMajorNotificationControl`, by car select, and by the
      Settings list.
    - The game maps small prompts to the root texture (50 px HiRes) and large ones to
      `Medium/` (100 px).
    - Revision 2 pointed both at `Medium/`, so menu prompts are 100 px textures
      squeezed to about 40 px.
  - **Size test 2 (2026-10-24, `outputs/teste-tamanho-icones-2`).** Starts
    from revision 5. `G29_All_ButtonN` (small) now points to the root entries, which are
    pre-scaled with a Lanczos filter: 1–4 at 50 px (the game's own size), 5–8 at 64 px,
    9–25 at 40 px. Large prompts and the Settings list keep the 100 px `Medium/`
    textures.
  - Size test 2 result: the ✕ and □ icons (50 px) still showed a dotted outer ring.
    The other groups were not compared.
  - **Art cause.** The game's own `Raw_Controller_Button_Background` (50 px) is a light
    disc with a **thick dark ring**, about 10% of the diameter. Our art has a thin light
    ring of 12/400 (3%), about 1 px on screen, which cannot render cleanly.
  - **Ring test (2026-10-24, `outputs/teste-anel`).** All small prompts use
    50 px root textures; only the ring width changes: 1–4 at 28/400, 5–8 at 40/400,
    9–25 unchanged (12/400) as a control.
    - Result: the 28/400 ring (✕ □) looked better than the thin one but was still
      slightly jagged.
  - **No-ring test (installed 2026-10-24, `outputs/teste-sem-anel`).** The user asked
    to drop the border. The ring is painted in the disc colour, leaving a plain dark
    disc and the symbol. It covers every button and both sizes: small prompts on 50 px
    root textures, and large prompts plus the Settings list on 100 px `Medium/`
    textures.
    - Result: the edge is smoothest, but still slightly irregular. Accepted, and kept
      installed.
  - **Tool build (2026-10-24, `0.1.0-test-002`).** Same art and sizes as the no-ring
    test, but resized with premultiplied-alpha Lanczos-3 and encoded with BCnEncoder.NET
    instead of `texconv.exe`.
    - Result: the user reports the small prompts look smoother, and the rough edge
      seems to be gone. Which of the two changes caused it has not been isolated. The
      limitation stays documented until it is confirmed over more play.

## Native prompt art and device recognition

Read-only inspection of an unpatched install (3.461.691.0) and web research, 2026-10-24.
The full report is local, in `_legacy/research/`.

- **Prompt art exists for three device classes only:** Xbox gamepad, generic raw
  controller and keyboard.
  - `ControllerIcons.zip`: Xbox glyphs only (A/B/X/Y, Menu/View, bumpers, triggers,
    sticks, D-pad directions), root and `Medium/`.
  - `KeyboardIcons.zip`: arrow keys and a few generic keys.
  - A name scan of the archives under `media/` found no PlayStation art and no art for
    any named wheel.
- **The stock UI never references `Wheel_Controller_N`.** It draws the number as text
  over `Raw_Controller_Button_Background`. Replacing textures alone does not change the
  prompts. A Nexus comment reports the same, from a player who only edited `WheelIcons.zip`.
  The XAML patch is needed.
- **The UI sees no device model.** `InputDeviceType` has three values in the XAML:
  `GamepadWheel`, `RawGameController` and `KeyboardAndMouse`. `ControllerButtonType` uses
  Xbox names only. `UI.zip` has no hits for PlayStation, DualSense, G29, Logitech, Fanatec
  or Thrustmaster.
- **The engine does recognise wheels by VID/PID, outside the UI:**
  - `media/inputmappingprofiles.zip` (99 entries) holds default bindings for named
    wheels, for example the G29 with `PrimaryDeviceVidPid="0x046dc24f"`.
  - `media/wheeltunablesettingspc.zip` (47 entries) holds force-feedback settings named
    by VID/PID, for example `ControllerFFB-0X046DC24F.ini`.

  A recognised wheel gets bindings and force feedback, never glyphs. These files are a
  possible source for a wheel catalog and for default button numbers; that is unverified.
- **No native or third-party fix found** as of 2026-10-24:
  - FH5 and FH6 on PC show Xbox prompts only. PlayStation pads need Steam Input or
    DS4Windows, or the Nexus FH6 mod #2 "PlayStation Controller Icons (DualSense)",
    which swaps gamepad glyphs and does not touch wheels.
  - That mod was uploaded on 2026-05-12, and v1.1 came out on 2026-05-16. The Nexus page
    showed 311 endorsements and 29,342 unique downloads on 2026-10-24. It installs by
    copying a `media` folder over the game. Its assets need the author's permission to
    reuse.
  - Every wheel reported in FH5 and FH6 shows numbers, Xbox-licensed ones included.
  - **A DualSense without a converter does not work in the game** (in-game test,
    2026-11-07, Microsoft Store version, PS5 controller over USB, no DS4Windows or Steam
    Input, G29 also connected). The game ignores its input, so it never shows numbers or
    prompts.
    - Windows lists it as an HID game controller (`VID_054C&PID_0CE6`, interface
      `MI_03`); no HidHide, ViGEm or remapper was installed or running.
    - The legacy joystick API (winmm, the DirectInput view) sees it: 15 buttons.
    - `Windows.Gaming.Input.RawGameController.RawGameControllers` does **not** list it;
      it only lists the G29 (25 buttons, 4 axes, 1 switch). The UI's
      `InputDeviceType.RawGameController` suggests the game reads devices through that
      API, which would explain why the game never sees the pad.
    - With the G29 disconnected and only the DualSense plugged in, WGI lists no
      `Gamepad` and no `RawGameController`, while winmm still sees the pad. The G29 is
      not the cause: Windows itself does not expose a wired DualSense to WGI on this PC.
      Why is not confirmed (no official source found). Bluetooth was not tested.
    - Web research (2026-11-07) found no source that explains the exclusion. A 2020
      Microsoft Q&A answer says a DualShock 4 did appear as a `RawGameController` then,
      so the behaviour may have changed or may differ for the DualSense.
  - **Hypothesis, unconfirmed:** the game shows Xbox glyphs for devices WGI exposes as
    `Gamepad` (Xbox 360 `xusb` or Xbox One GIP drivers; generic pads in X-input mode
    present themselves as an Xbox 360 pad) and numbers for devices it only sees as
    `RawGameController`. Converters (DS4Windows, DualSenseX, x360ce and Steam Input)
    all create a virtual Xbox pad through ViGEmBus or Steam; none exposes a pad as a raw
    controller. A virtual generic HID joystick such as vJoy might reach WGI as a raw
    controller; untested.
  - A PlayStation pad is only usable through a converter that makes it an Xbox pad,
    which gets Xbox glyphs; that case is the gamepad-glyph mod's, not this tool's.
  - Steam Input ignores wheels.
  - Virtual-pad tools (x360ce, ViGEmBus + HidHide) would give Xbox glyphs at the cost of
    wheel features. ViGEmBus was archived in 2023.

### Wheel catalog sources (2026-10-24)

`catalog.json` lists 63 models for Logitech, Thrustmaster, Fanatec, MOZA, HORI and
Turtle Beach. The full research is local, in `_legacy/scratch/catalog-research.md`.

- **Models:** the FH6 "Supported Wheels and Devices" article on support.forza.net (last
  updated 2026-05-19). Nacon and Mad Catz are on that list but not in the catalog yet.
- **VID/PIDs:** public sources only. These are the Linux `hid-ids.h`, `hid-tmff2.h` and
  `hid-ftec.h`, the oversteer `wheel_ids.py` and `usb.ids`. The T-GT id (044f:b684)
  comes only from a driver database. 16 models have no public id and get no suggestion.
- **Cross-check:** the game's `inputmappingprofiles.zip`, read only. Some ids the game
  knows have no public source, and those were left out. Examples are 046d:c276 (likely
  the RS50) and 046d:c261 (a second G920 id).
- **Fanatec:** rims report the base's id, so each rim lists every base id, and rims come
  before bases in the file. Detection suggests the first match, and the player corrects
  it.
- **Unverified:** the style of the G25, G27, MOMO, the Fanatec rims and the MOZA bases.
  The platforms of the T248X, T98, T598, T128, RS50 and the Fanatec bases and rims are
  also unverified; the Fanatec ones are listed as "PC" only.

## Open issues

- **Coexistence with Nexus FH6 mod #2:** which files it replaces is unknown. If it
  replaces `UI.zip`, the tool reports an unknown state.
- **White disc on the "Dirigir" (Drive) prompt** in the pause menu bottom bar, seen
  during size test 1. The decoded test textures are correct, so its source is unknown.
- **No pedal or steering icons.** Axis rows ("Eixo 1/3/4") stay as text and the game
  has no pedal art.
  - Plan: draw our own icons and add per-profile axis triggers in the new tool.
- **D-pad prompts in gameplay** have not been checked.
- **Diagonal D-pad directions** stay as text; there is no game icon for them.
- **Device number:** only Device 1 is matched. A setup where the wheel is not Device 1
  falls back to text.
- **One profile at a time:** the game exposes no VID/PID to the UI.

## Legacy builds

These are kept in `_legacy/` (not part of the new project).

| Revision | Output folder | Contents |
|---|---|---|
| 1 | `outputs/teste-g29` | First test (button X) |
| 2 | `outputs/teste-g29-nitido` | Sharper rendering test |
| 3 | `outputs/g29-completo` | All 25 buttons in gameplay/menus |
| 4 | `outputs/g29-completo-menu` | Settings list attempt (failed, UTF-8 compare) |
| Diagnostic | `outputs/diagnostico-config` | Rounds 1–4 above |
| 5 | `outputs/g29-completo-menu-v2` | Rev 3 + Settings list with fold converter + D-pad |
| Size test 1 | `outputs/teste-tamanho-icones` | Rev 5 + 256/160/100 px prompt textures |
| Size test 2 | `outputs/teste-tamanho-icones-2` | Rev 5 + small prompts on pre-scaled root textures (50/64/40 px) |
| Ring test | `outputs/teste-anel` | Size test 2 at 50 px with thicker outer rings (28/40/12 of 400) |
| No-ring test (installed) | `outputs/teste-sem-anel` | Plain dark disc, no outer ring; small 50 px, large 100 px |

Each output folder contains:

- `patch/`: the patched files.
- `backup/`: the originals.
- `manifest.json`: SHA-256 hashes of the original, patched and previously patched files.
- `Gerenciar-Teste.ps1`: the manager script, with actions `Verificar | Instalar |
  Restaurar`. It refuses to run while the game is open, checks every hash, and rolls
  back on failure.

Build scripts are in `_legacy/work/`: `build_full.py` (rev 3), `build_diagnostic.py`,
`build_menu_v2.py` (rev 5), `build_size_test.py`, `build_size_test2.py`, `build_ring_test.py` and `build_noring_test.py`.
