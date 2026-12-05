<div align="center">

<img src="docs/images/logo.png" width="96" alt="FH6 Button Icons Fix logo">

# FH6 Button Icons Fix

**See your wheel's real buttons in Forza Horizon 6, not "Button 3". Works with any wheel.**

[![Release](https://img.shields.io/github/v/release/marinsgabriel1997/fh6-button-icons-fix?label=release)](https://github.com/marinsgabriel1997/fh6-button-icons-fix/releases/latest)
[![License](https://img.shields.io/github/license/marinsgabriel1997/fh6-button-icons-fix?label=license)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)](#install)

[**Download**](https://github.com/marinsgabriel1997/fh6-button-icons-fix/releases/latest) · [Supported wheels](#supported-wheels) · [Add your wheel](CONTRIBUTING.md)

<img src="docs/images/main-window.png" width="460" alt="The FH6 Button Icons Fix window">

</div>

Forza Horizon 6 only has button art for gamepads and a few wheels. On any other wheel,
every prompt shows a dark circle with a number, and the controls menu lists
"Device 1: Button 3". You are left guessing which button that is.

FH6 Button Icons Fix replaces those numbers with your wheel's real buttons: ✕, ○, L1, the
shifter gears, and so on. The icons show up in races, in menus and in
**Settings → Controls → Wheel**.

<p align="center">
  <img src="docs/images/in-game-controls.png" width="640" alt="Settings, Controls, Wheel in Forza Horizon 6 with a Logitech G29: every action shows the wheel's real button, such as triangle, L1, R1 and square">
</p>

## Supported wheels

**Any wheel that shows numbers in the game works.** Some wheels come with a
ready-made mapping. For any other wheel, map it yourself in a few minutes: click
**Create profile** and press each button the app asks for. No programming is needed.
See [Map your wheel](#map-your-wheel).

Ready-made mappings:

| Wheel | Status |
| --- | --- |
| Logitech G29 (PC, PS4, PS5) | All 25 buttons and the D-pad, tested in game |
| Logitech G923 (PC, Xbox One, Xbox Series X\|S) | 16 buttons and the D-pad, with icons drawn after the wheel's own buttons; the controls menu is confirmed in game on Steam |

When the app sees your wheel connected, it selects it for you and tells you whether a
mapping exists. Shared mappings are added to the next version for everyone.

## Install

1. [Download](https://github.com/marinsgabriel1997/fh6-button-icons-fix/releases/latest) the
   `fh6-button-icons-fix-…-win-x64.zip` file.
2. Extract the whole zip to a folder of your choice. Keep `fh6-button-icons-fix.exe`
   together with the `profiles` and `symbols` folders and `catalog.json`.
3. Open `fh6-button-icons-fix.exe`.

There is no installer, and you don't need to install anything else. It works on
Windows 10 or 11 (64-bit) with Forza Horizon 6 from the Xbox app / Microsoft Store or
from Steam (on Steam the icons are confirmed in the controls menu; prompts during play
are not confirmed yet).

**Windows may warn you the first time** ("Windows protected your PC"), because the app is
not digitally signed. Click **More info** and then **Run anyway**.

## Use

1. **Close Forza Horizon 6.**
2. Open FH6 Button Icons Fix. It finds the game by itself.
3. Pick your wheel and click **Install icons**.

Start the game: the prompts now show your wheel's buttons.

<img src="docs/images/installed.png" width="460" alt="The window after installing the icons">

- **To undo:** close the game and click **Restore original**.
- **After a game update** the numbers come back. Open the app and follow what it says.
  Usually that is **Use current files as originals** and then **Install icons** again.
- **If the app can't find the game:** click **Browse…** in the **Game** card and pick
  the game's `Content` folder.

The app keeps a backup of the original files and checks every file before and after a
change. It doesn't run while the game is open, and it undoes everything if something
fails.

After installing, the app asks **Do the icons match your wheel's buttons?** Your answer
opens the mapping's page on GitHub, where a 👍 or 👎 helps other players pick the right
mapping.

## Map your wheel

1. Connect the wheel and open the app. If it says your wheel isn't mapped yet, click
   **Create profile**; you can also use the **Create a profile** card to map the
   connected wheel at any time. The mapping steps open in the same window.
2. If the app doesn't recognise your wheel, pick the style of its buttons
   (PlayStation or Xbox) first.
3. Press each button the app shows. If your wheel doesn't have one, click
   **My wheel doesn't have it**. Then map the shifter, or click **No shifter**, and any
   extra buttons.
4. Save. The profile works on your PC right away: click **Install icons**.

Then click **Send to the developer** to share the mapping. It opens a GitHub issue that
is already filled in, and the mapping is added to the next version for everyone with
that wheel. If you don't use GitHub, click **Copy mapping** and paste it anywhere you
can reach the developer. The screen shows exactly what is sent: the mapping, the
wheel model, the game version and the name you choose to be credited with.

To remove a profile you made, select it and click **Delete** next to its credit line.

## Make it look like your wheel

The built-in icons are the usual PlayStation and Xbox symbols. If a button on your wheel
looks different, such as a shift paddle or a dial, a profile you made can show your own
picture for it and carry your own name for it, such as "Left paddle".

<p align="center">
  <img src="docs/images/in-game-custom-icons.png" width="520" alt="Settings, Controls, Wheel in Forza Horizon 6 with a Logitech G923 and custom icons: the shift paddles, the View and Menu buttons and RSB are drawn in the shape they have on the wheel">
</p>

That is the Logitech G923 profile: the shift paddles, View, Menu and RSB are drawn in
the shape they have on the wheel.

1. After saving a new profile, click **Customize** on the **Profile saved** screen. For
   a profile you already have, select it and click **Customize** next to its credit
   line.

   <img src="docs/images/customize-after-saving.png" width="460" alt="The Profile saved screen with the optional card Make it look like your wheel and its Customize button">

   <img src="docs/images/customize-wheel-card.png" width="460" alt="The wheel card of a profile made on this PC, with the Customize link next to Delete and the wheel's own icons">

2. For each button, click **Choose picture** and pick a PNG file, and type a name if you
   want one. **Use built-in** puts the usual icon back.

   <img src="docs/images/customize.png" width="520" alt="The Customize window: one row per button with its picture, a name box, Choose picture and Use built-in">

3. Click **Done**, then **Install icons** to see the pictures in the game.

A good picture has a transparent background, is 400×400 pixels and is drawn bold, because
the game shows it at about 40 pixels. Give a dark button a light edge so it stays visible
on the game's dark backgrounds. The names are only shown in the app; the game shows the
pictures. Details are in [docs/profile-format.md](docs/profile-format.md#custom-icons-and-labels).

## Report a problem

[Open a bug report](https://github.com/marinsgabriel1997/fh6-button-icons-fix/issues/new?template=bug-report.yml)
and attach the app's log. To find it, click **Open** next to **Backups** in the Game
card and open `logs\app.log`. The log stays on your PC: it is only shared when you
attach it, and it contains your folder paths, wheel and game version.

## Good to know

- **Only one wheel at a time.** The game tells its menus the button number, not which
  wheel is connected.
- **The controls menu only shows icons for Device 1**, the first controller the game
  lists.
- **Throttle, brake, clutch and steering stay as text.** The game has no art for them.
- **Small menu icons may have slightly rough edges**, because of how the game draws
  small images.
- **With many game languages installed, some may be left out of the controls menu.** The
  game only starts when its UI archive keeps its exact size, so the app fits as many
  languages as there is room for, yours first, and tells you which ones were left out.
  In those languages the controls menu keeps the text; the prompts still show the icons.
- **Game languages you install later** only get the icons in the controls menu after you
  install the icons again.

## Disclaimer

FH6 Button Icons Fix modifies Forza Horizon 6 UI files on your computer. The
[Forza Support FAQ](https://support.forzamotorsport.net/) states that modifying game
files is not allowed. Use it at your own risk. You can restore the original files at any
time.

This project is not affiliated with or endorsed by Microsoft, Turn 10 Studios,
Playground Games or any wheel manufacturer. All trademarks belong to their owners.

## For contributors and developers

- [CONTRIBUTING.md](CONTRIBUTING.md): add a wheel or a mapping, report a problem, build
  and test the code.
- [docs/how-it-works.md](docs/how-it-works.md): how the patch works, step by step.
- [docs/product.md](docs/product.md): scope, roadmap and limitations.
- [CHANGELOG.md](CHANGELOG.md): what changed in each version.

To check a download, compare `Get-FileHash .\<file>.zip` (PowerShell) with the
release's `SHA256SUMS.txt`.

## License

[MIT](LICENSE) © Gabriel de Marins
