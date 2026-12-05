# 005 — Steam startup fix, custom icons and the G923 profile

- Status: Waiting for the Milestone
- Priority: High
- Created on: 2026-12-04

## Goal

- Forza Horizon 6 on Steam must start with the icons installed, whatever the number of
  installed languages.
- A profile can show a wheel's buttons the way they really look: its own pictures and
  its own button names, set in the app without editing files.
- Ship a Logitech G923 (Xbox) profile with icons drawn after the wheel's own buttons.

## Context

- This plan comes from a contributor's fork (GitHub user `arcataroger`) and is proposed
  to the project as one pull request. It was written after the work, to record it in
  the project's format; the phases below describe what was done.
- 0.3.0 was tested on the Microsoft Store build with two languages installed. The
  contributor's install is the Steam build (app 2483190, build 498592) with all 24
  languages and a Logitech G923 (Xbox).
- With a builder-made G923 profile installed by 0.3.0, the game closed by itself 12 to
  30 seconds after starting (exit code 0, no crash dump).
- Until now `docs/profile-format.md` said a profile could not bring its own art; every
  icon came from the built-in symbols.

## Decisions taken with the user

The user here is the contributor.

- Find the cause of the startup quit by changing one variable per launch, and fix it in
  the tool.
- Extend the app so a profile can carry custom icons (transparent PNG) and custom text
  labels such as "LSB" or "Left paddle", with a guided, optional screen in the app.
- Draw the G923 icons from the vector art on page 6 of Logitech's setup guide: real
  button shapes, black buttons, white legends, the Xbox colours for A/B/X/Y.
- Later adjustments: smaller LB/RB, Menu and View legends, bigger +/−, a white edge on
  every icon for dark backgrounds, every legend centred, LB/RB matched to each other
  and A/B/X/Y matched to one another.
- Chat language rule in `AGENTS.md`: the user's usual language, Portuguese by default.

## Technical decisions (agent)

- **UI archive layout.** The game quits when `media/UI.zip` is not exactly its original
  size (see `docs/research-notes.md` § Steam build). The patched archive keeps the
  original size and every entry's data offset.
  - Languages are added to the Settings-list triggers one at a time while the layout
    holds: the Steam language, the Windows display language, English, then the rest.
  - Languages that do not fit are reported to the user; their Settings list keeps the
    text and gameplay prompts still get icons.
  - The install is refused when not even one language fits, and the verification step
    refuses any patched `UI.zip` with another layout.
- **Profile format stays 2.** `icons/<symbol id>.png` and `labels` are optional
  additions; existing profiles load unchanged.
- **Custom art belongs to the profile, by symbol id.** No new symbol ids and no change
  to the built-in symbols.
- **Customize edits local profiles only.** Shipped profiles are never written to.
- **No game data and no generator in the repository.** The script that draws the G923
  icons reads Logitech's PDF and stays local (`_legacy/g923-icons/`); only the 16 PNGs
  are in the profile.

## Scope

- Core: `AlignedZip.HasSameLayout`, `PatchBuilder` language fitting, `Installer`
  language priority and layout check, `SteamLanguage`, `GameLanguagePriority`,
  `ProfileLoader` custom icons and labels, `ProfileCustomizer`.
- App: `CustomizeWindow`, the **Customize** link on the wheel card, the Customize card on
  the builder's saved page.
- Data: `profiles/logitech-g923-xbox/`.
- Docs: README, CHANGELOG, `AGENTS.md`, `docs/research-notes.md`, `docs/how-it-works.md`,
  `docs/profile-format.md`, `docs/product.md`.
- Out of scope: a version bump and release (the maintainer decides them), a compact
  per-language substitution that would fit all 24 languages (open idea in the research
  notes), SVG input for custom icons.

## Desired state

- The game starts with any profile installed on Steam and on the Microsoft Store build.
- A player with a builder-made profile opens **Customize**, picks a PNG and types a name
  per button, and the app and the game show them.
- The G923 (Xbox) appears in the wheel list with its own icons.

## Risks

- The size rule was observed on the Steam build only. The Microsoft Store build accepted
  a different size in 0.3.0; keeping the size there is harmless.
- With many buttons or languages, fewer languages fit. A profile with more buttons than
  the G923's 16 leaves room for fewer than 14 of 24.
- The G923 icons are derived from Logitech's guide artwork and the `home` icon shows the
  Xbox logo, while the built-in symbols deliberately use neutral art. The maintainer
  decides whether the project ships them.
- Custom per-profile art reverses an earlier project statement; the maintainer decides
  whether to take it.

## Assumptions

- The game's check is on the archive's size or layout, not on its content: content
  changes inside the same layout ran in every test.

## Validation strategy

- Automated: Core xUnit tests with synthetic archives for the layout check, the language
  fitting and its report, the language priority, custom icon and label loading and
  validation, and `ProfileCustomizer`.
- Build with warnings as errors and a publish of the test build.
- In game (contributor): the game starts; prompts and the Settings list show the icons.
- Milestone (user): the checks below.

## Phase 1 — Find the startup quit

- [x] Reproduce: profile installed with 0.3.0, game exits by itself with code 0.
- [x] Launch variants that differ in one thing (languages, characters, trigger count,
      texture archives, an untouched archive with one extra entry).
- [x] Record every variant and result in `docs/research-notes.md`.
- Criterion: one rule explains every variant.
- Result: 12 launches. Every variant whose `UI.zip` kept its 2,535,012 bytes ran; every
  variant with another size quit, including the original archive plus one small entry.
  The texture archives may change size.

## Phase 2 — Keep the UI archive layout

- [x] `AlignedZip.HasSameLayout`.
- [x] `PatchBuilder` adds languages in priority order while the layout holds, reports
      the ones left out and refuses when none fits.
- [x] `SteamLanguage` and `GameLanguagePriority`; `Installer` passes the priority and
      verifies the layout before installing.
- [x] Tests for each.
- Criterion: build and tests pass; installed on the Steam install, `UI.zip` keeps its
  size and the game stays open.
- Result: `UI.zip` 2,535,012 bytes after the install; the game was still running after
  90 seconds. 14 of 24 languages fit with the G923 profile; HU, IT, JP, KO, NL, NO, PL,
  RU, SV and TR are left out.

## Phase 3 — Custom icons and labels

- [x] `ProfileLoader` reads `icons/<symbol id>.png` and `labels`, with validation errors
      for wrong names, non-PNG files, unknown symbols and bad label lengths.
- [x] `ProfileCustomizer` sets and clears an icon and writes labels, for local profiles.
- [x] `CustomizeWindow`, the **Customize** link and the builder's Customize card. Rows
      have a fixed height and the "Use built-in" button keeps its space when hidden.
- [x] Tests, and the format doc.
- Criterion: build and tests pass; the window opens from both places without errors in
  `logs\app.log`.
- Result: met. The screens were rendered from the app's own code to images (wheel card,
  Customize for an existing and for a new profile, the builder's saved page) and checked;
  the pictures are in `docs/images/` and the README. After that check the icon tile was
  made dark, so white edges show, and the name box lost its doubled padding. Clicking
  through the window by hand is left to the Milestone.

## Phase 4 — Logitech G923 (Xbox) profile

- [x] `profiles/logitech-g923-xbox/profile.json`: 16 buttons, style `xbox`, labels for
      the paddles and LSB/RSB.
- [x] 16 icons from the guide's vector art, 400×400, transparent background.
- [x] Adjustments asked by the contributor: legend sizes, a 16 px white edge, every icon
      centred on its drawn pixels, mirrored pairs (LB/RB, LSB/RSB, View/Menu) with the
      same legend size and mirrored position, A/B/X/Y letters of one height centred on
      their caps.
- Criterion: `ShippedProfileTests.ProfilesFolder_LoadsWithoutErrors` passes; each icon
  checked against centre guides at 400 px.
- Result: met; the drawn pixels of every icon are centred within half a pixel.

## Phase 5 — Docs and test build

- [x] README, CHANGELOG (`Unreleased`), `docs/research-notes.md`, `docs/how-it-works.md`,
      `docs/profile-format.md`, `docs/product.md`, `AGENTS.md`.
- [x] Test build in `releases/test/fh6-button-icons-fix-0.4.0-test-005/`.
- Criterion: build with 0 warnings, every test passes, the test build starts.

## Milestone — User validation

Test build: `releases/test/fh6-button-icons-fix-0.4.0-test-005/`.

- [x] Steam, 24 languages: the game starts and stays open with the G923 profile
      installed (2026-12-04, agent check with the contributor's install; the contributor
      had reported "It launched this time" for an earlier same-size variant).
- [ ] Gameplay and menu prompts show the G923 icons, including the white edge on dark
      backgrounds, at the small and the large size.
- [x] **Settings → Controls → Wheel** shows the icons in the game's language
      (2026-12-04, contributor's screenshot in English: A, Y, both paddles, Menu, View
      and RSB; `docs/images/in-game-custom-icons.png`).
- [ ] Buttons 19–23 (+, −, dial) show their icons on the Steam build.
- [ ] **Customize** from the wheel card: choosing a picture, typing a name and "Use
      built-in" work, and no row moves while doing so.
- [ ] **Customize** from the builder's saved page opens the same window for the new
      profile.
- [ ] After a language is left out, the app names it in the status text.
- [ ] Microsoft Store build: the shipped G29 profile still installs and shows the same
      icons as 0.3.0.
- [ ] Restore puts back the original files.
- [ ] Maintainer decisions: shipping art derived from Logitech's guide and the Xbox
      logo; per-profile custom art as part of the format; the version for the release.
