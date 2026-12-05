# How it works, end to end

This guide walks through the whole process of giving a racing wheel real button icons in
Forza Horizon 6. It starts with finding the game files and ends with restoring the
originals. The raw findings, test results and open issues are in
[research-notes.md](research-notes.md).

Everything below was first done by hand, with Python scripts, during the G29 work. The
`fh6-button-icons-fix` tool now automates the same steps: the player only picks a wheel
profile, and the profile builder covers step D.

> Modifying game files is against the Forza FAQ. Back up the originals first; a game
> update or a file verification in the Xbox app or Steam will overwrite the patch.

## Overview

```text
 wheel buttons ──► button numbers ──► symbols (built-in PNG art)
                                          │
                                          ▼
                     textures (.swatchbin, BC7) ──► WheelIcons.zip (normal + HiRes)
                                                              │
 UI XAML (styles, textures, settings list) ──► UI.zip ────────┤
                                                              ▼
                         verify (CRC, 4096 alignment, SHA-256) ──► install ──► test ──► restore
```

We change three game files and add nothing else to the install:

1. `media/UI.zip` holds the UI layout (XAML). It decides **which image** a prompt shows.
2. `media/UI/Textures/Data_Bound/WheelIcons.zip` holds the normal-resolution images.
3. `media/UI/Textures/HiRes/Data_Bound/WheelIcons.zip` holds the high-resolution images.

## A. Find the game install

| Store | Typical `Content` folder |
|---|---|
| Xbox app / Microsoft Store | `<drive>\XboxGames\Forza Horizon 6\Content` (here: `D:\JOGOS\MICROSOFT\Forza Horizon 6\Content`) |
| Steam | `<library>\steamapps\common\ForzaHorizon6` (same `media\...` layout, no `Content` folder) |

The game version is in `Content\appxmanifest.xml`, in the `Identity` element's
`Version` attribute (tested build: `3.461.691.0`). Record it with every patch: a game
update can change the files and invalidate it.

## B. Back up the originals

Copy the three files somewhere outside the game folder and record their SHA-256 hashes.
They are the only way back, short of a game repair or reinstall.

```powershell
Get-FileHash -Algorithm SHA256 "media\UI.zip", `
  "media\UI\Textures\Data_Bound\WheelIcons.zip", `
  "media\UI\Textures\HiRes\Data_Bound\WheelIcons.zip"
```

## C. Understand why the game shows numbers

FH6 recognises only some wheels. Any other wheel is treated as a generic
`RawGameController`. For those, every prompt shows a generic dark circle
(`Raw_Controller_Button_Background`) with the **button number** on top, and the Settings
list shows text such as `Device 1: Button 3`.

To see this yourself:

1. Open a copy of `media/UI.zip` with any ZIP library. It contains 455 entries, all XAML
   files for the ForzaUI engine (a WPF-like dialect).
2. Search for `RawControllerForegroundText`. It appears in the style
   `A_Style_ControllerButtonControl_ControllerInputIcon` in
   `Resources/Anthem/Global_DefaultStyles.xaml`. That style draws every button prompt.
3. Search for `RemapButtonValueText`. It appears in `Scenes/Anthem/A_InputOptions.xaml`,
   the Settings → Controls remap list.
4. Image paths such as `/ForzaUI;component/Textures/Data_Bound/WheelIcons/Medium/Wheel_Controller_1.png`
   point to `Medium/Wheel_Controller_1.swatchbin` inside `WheelIcons.zip`. The `.png`
   extension is virtual.

The plan follows from this: keep the game's logic, and add rules that say "when a raw
controller shows number N, draw image N instead of the text".

## D. Map each physical button to its number

The game shows the button number itself, so no external tool is needed.

1. Open Settings → Controls → Wheel and pick a custom layout.
2. Choose an action, press a physical button and note the number the row shows
   ("Button N"). The number is **1-based**; the game's profile XML counts from 0.
3. Repeat for every button, including shifter gears, dials and the D-pad. The D-pad shows
   up as `Switch 1 Up/Down/Left/Right`, not as button numbers.
4. Note the axis numbers as well (steering, throttle, brake, clutch) for future axis
   icons.

The G29 map is in [research-notes.md](research-notes.md#g29-button-map).

The app's profile builder does the same through Windows: it reads the wheel as a
`Windows.Gaming.Input.RawGameController`, whose button index + 1 is the game's number
(checked on the G29). It asks for each standard button in turn and takes a press only
when it is stable, because shifters bounce between two gears and dials send short
pulses. Then it saves a profile that maps each number to a symbol id
([profile-format.md](profile-format.md)). The D-pad is recorded as the POV switch
(`"dpad": "game"`) or as button numbers.

## E. Draw the icons

The app ships one 400×400 RGBA PNG per symbol in `symbols/playstation/`,
`symbols/xbox/` and `symbols/common/`, so profiles carry no art unless they want their
own (a profile's `icons/<symbol-id>.png` replaces the built-in art of that symbol, see
[profile-format.md](profile-format.md#custom-icons-and-labels)). The art is centred on
a transparent background, in a style close to the game's own prompts: a plain dark disc
with the symbol (✕ □ ○ △ in PlayStation colours, A B X Y in Xbox colours, or a text
label like `R1`, `G3`, `PS`), with **no outer ring**. The G29 icons became the
PlayStation and common art; `tools/make-symbols` draws the rest and never overwrites an
existing file.

Keep the art bold, with thick lines. Menu prompts are only about 35–40 px on screen, so
a 400 px line narrower than about 25 px ends up around 1 px wide and looks dotted. A thin
light outline was the worst case we tested. Even a plain disc keeps a slightly rough
edge in menus, an engine limitation we accepted; see
[research-notes.md](research-notes.md#prompt-sharpness-accepted-limitation).

## F. Convert the icons to game textures

The game reads `.swatchbin` textures, not PNG.

| Part | Details |
|---|---|
| Header | 140 bytes, `burG` magic |
| Payload | Right after the header, BC7 pixels (format 9), 16 bytes per 4×4 block, one mip level |

To write a texture of a different size, update these header fields: file size (offset
12), payload size (offsets 36, 40 and 128), width (76) and height (80). See
[research-notes.md](research-notes.md#textures).

For each icon and each target size:

1. Take an existing texture of the right size as a template, for example
   `Medium/Wheel_Controller_1.swatchbin` from the same archive.
2. Resize the PNG into the template's width and height, keeping the aspect ratio
   ("contain").
   Resize with premultiplied alpha (Lanczos) so transparent edges do not turn dark.
3. Encode it to BC7 (one mip level). Encode the pixels as they are: straight alpha, no
   colour-space conversion. A texture decoded from the validated build matches its
   source PNG exactly.
4. Write the new payload into a copy of the template header.

The legacy scripts used Microsoft's `texconv.exe` (DirectXTex, May 2026 release) and
`replace_payload()` from
[forza-horizon-icon-tools](https://github.com/sfthiago/forza-horizon-icon-tools)
(MIT) for steps 2–4. The tool uses BCnEncoder.NET instead.

Sizes per archive:

| Archive | Root entries | `Medium/` entries |
|---|---|---|
| `Data_Bound/WheelIcons.zip` | 25×25 | 50×50 |
| `HiRes/Data_Bound/WheelIcons.zip` | 50×50 | 100×100 |

The original archives have slots 1–16. A wheel with more buttons needs new entries
`Wheel_Controller_17` … `_N`, in both the root and `Medium/` variants. The G29 needs 25,
so each archive grows from 34 to 52 entries.

## G. Teach the UI to use the icons

All XAML edits are inside `media/UI.zip`. Keep every edited file **pure ASCII** (the
game's own XAML has no non-ASCII bytes and no BOM). Write accented characters as
character references such as `&#xE3;`.

### G1. Declare the images (`Resources/Anthem/Global_Textures.xaml`)

Add one resource per button and size before `</ResourceDictionary>`. Follow the
game's own convention:

- Small prompts (menu bottom bar) use the root texture.
- Large prompts (`UseLargeIcon=True`: HUD press-button prompts and the Settings list) use
  the `Medium/` texture.

The UI has no mipmaps, so a texture much larger than its on-screen size looks jagged.
Pointing both sizes at `Medium/` (revisions 2–5) caused exactly that. Use the
game's own sizes: in the HiRes archive, 50 px for root textures and 100 px for `Medium/`.
The engine accepts other sizes, but bigger textures did not look better.

```xml
<ImageSource x:Key="G29_All_Button3">/ForzaUI;component/Textures/Data_Bound/WheelIcons/Wheel_Controller_3.png</ImageSource>
<ImageSource x:Key="G29_All_Button3_Large">/ForzaUI;component/Textures/Data_Bound/WheelIcons/Medium/Wheel_Controller_3.png</ImageSource>
```

### G2. Swap the prompt image (`Resources/Anthem/Global_DefaultStyles.xaml`)

In the style `A_Style_ControllerButtonControl_ControllerInputIcon`, add triggers before
`</Style.Triggers>`. The trigger below is for button 3, small layout. The large layout
adds a third condition, `UseLargeIcon` equal to `True`, and uses the `_Large` resource.

```xml
<MultiDataTrigger>
  <MultiDataTrigger.Conditions>
    <Condition Binding="{Binding InputDeviceType, RelativeSource={RelativeSource AncestorType=local:ControllerButtonControl}}" Value="{x:Static local:XAMLInputDeviceType.RawGameController}" />
    <Condition Binding="{Binding RawControllerForegroundText, RelativeSource={RelativeSource AncestorType=local:ControllerButtonControl}}" Value="3" />
  </MultiDataTrigger.Conditions>
  <Setter Property="ImageSource" Value="{StaticResource G29_All_Button3}" />
</MultiDataTrigger>
```

The number would still be drawn on top of the icon. To hide it, give the
`FZTextBlock` bound to `RawControllerForegroundText` its own style, based on
`A_Style_FZTextBlock_HorizonA`. The style's default `Color` is the original black, and
its triggers set `Color` to `#00000000` (transparent) for every mapped number.

### G3. Icons in the Settings list (`Scenes/Anthem/A_InputOptions.xaml`)

The row template is `<DataTemplate DataType="{x:Type local:CPInputCommand}">`.

1. Insert an icon element right before `<local:FZTextBlock x:Name="RemapButtonValueText"`:

   ```xml
   <local:FZMaterial x:Name="G29RemapIcon" Visibility="Collapsed" Width="36" Height="36"
                     Stretch="Uniform" VerticalAlignment="Center" Margin="0,0,8,0" />
   ```

2. Right before the `DataTemplate`, add a converter that folds `ã` to `a`. Trigger values
   containing `ã` never match the runtime text, so compare against ASCII instead.

   ```xml
   <local:StringSubstitutionConverter x:Key="G29_AsciiFold">
       <local:StringSubstitution Find="&#xE3;" Replace="a" />
       <local:StringSubstitution Find="&#xC3;&#xA3;" Replace="a" />
   </local:StringSubstitutionConverter>
   ```

3. Before `</DataTemplate.Triggers>`, add one trigger per text to replace, for every
   installed game language: `Dispositivo 1: Botao N` and `Device 1: Button N` for
   buttons, and `Dispositivo 1: Trocar 1 Para Cima` and `Device 1: Switch 1 Up` (and so
   on) for the D-pad, which uses the game's `A_BitmapImage_ControllerButton_DPadUp_Large`
   icons. Build the texts from the game's string tables (see
   [research-notes.md](research-notes.md#string-tables)) and fold them with the same
   converter. The tool writes one pair of substitutions per non-ASCII character in the
   generated texts, all the two-character (UTF-8 read as Latin-1) forms first.

   ```xml
   <MultiDataTrigger>
     <MultiDataTrigger.Conditions>
       <Condition Binding="{Binding SelectedItem.DataSource.IsWheelDataSource, ElementName=PART_GroupList}" Value="True" />
       <Condition Binding="{Binding Value, Converter={StaticResource G29_AsciiFold}}" Value="Dispositivo 1: Botao 3" />
     </MultiDataTrigger.Conditions>
     <Setter TargetName="G29RemapIcon" Property="ImageSource" Value="{StaticResource G29_All_Button3_Large}" />
     <Setter TargetName="G29RemapIcon" Property="Visibility" Value="Visible" />
     <Setter TargetName="RemapButtonValueText" Property="Visibility" Value="Collapsed" />
   </MultiDataTrigger>
   ```

Do not try to change `Text` from a trigger. The element sets `Text` locally, and a local
value always wins over a trigger setter.

Before packing, check that every edited file still parses as XML and is ASCII-only.

## H. Rebuild the archives

The engine is strict about archive layout. Rewrite each ZIP with
`write_replaced_zip(..., zip_style='preserve')` and check that:

- Entries keep their original order; new texture entries go at the end.
- Every CRC is valid.
- Every entry's data starts on a **4096-byte boundary**.
- **`UI.zip` keeps its original size**, with every entry's data at its original offset.
  The game quits at startup when this archive changes size (seen on the Steam build), so
  a patched XAML file has to fit, compressed, in the 4096-byte blocks its original had.
  The Settings texts are the part that grows: add languages while they fit, the
  player's own language first. See
  [research-notes.md](research-notes.md#steam-build-2026-12-04).
- Only the intended entries differ from the original.

## I. Verify before installing

Write a manifest that lists, for each of the three files:

- The relative path.
- The original SHA-256.
- The patched SHA-256.
- The SHA-256 of any earlier patched version you accept as a starting point.

Install only if the file in the game folder matches one of the known hashes. If it
matches none, the game was updated or the file was changed by something else, so stop.

## J. Install

1. Close the game. The installer refuses to run while `forzahorizon6` is running.
2. Copy the three patched files over the originals.
3. Re-hash the installed files and compare them with the manifest.
4. If any step fails, put the backed-up files back (rollback).

The legacy `Gerenciar-Teste.ps1` script does all of this with
`-Acao Verificar | Instalar | Restaurar`.

## K. Test in game

| Where | What to check |
|---|---|
| Gameplay prompts, for example "press ○ to …" | Icon instead of a number, no number drawn on top |
| Menu prompts (bottom bar) | Same |
| Settings → Controls → Wheel | Every button and D-pad row shows an icon; axis rows stay as text |
| Remapping | Bind an action to another button and confirm the icon follows |
| Each physical button | Pressing it triggers the action whose icon you expect |

When a rule does not work, test with colours first: a trigger that only changes `Color`
tells you whether a condition matches, without touching images.

## L. Restore

Run the manager with `Restaurar`. It puts back the original files and checks their
hashes. A game repair or reinstall also restores them, and so does a game update.

## Known limits

- **One wheel at a time.** The UI only sees the button number, not which wheel is
  connected.
- **Device 1 only** in the Settings list.
- **Slightly rough icon edges in menus.** Small prompts are drawn at about 35–40 px
  without mipmaps. The edge stays a little irregular even with a plain disc, so we
  accepted it.
- **No pedal or steering icons yet.** The game has no art for axes.
