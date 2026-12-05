# fh6-button-icons-fix project instructions

## Context and scope

- `fh6-button-icons-fix` is a Windows tool that replaces the generic button numbers Forza
  Horizon 6 shows for racing wheels with real button icons. Contributors add support for
  more wheels as profiles through pull requests; the Logitech G29 is the first profile.
- The product is a simple launcher: pick a wheel profile, then **Apply icons** or
  **Restore**. Scope, planned architecture and limitations are in `docs/product.md`.
- **Current state: 0.3.0 is the first public release.** The project covers racing
  wheels only; gamepads are out of scope (decided on 2026-11-07, see `docs/product.md`).
  - The G29 patch was researched and validated by hand with Python scripts, which live
    in `_legacy/` (local, not tracked).
  - The findings are in `docs/research-notes.md` and the full process is in
    `docs/how-it-works.md`.
  - Plan 002 built the tool; its Milestone was accepted on 2026-10-24. Plan 003 gave
    it a visual identity, a user-first README and `CONTRIBUTING.md`; its Milestone was
    accepted on 2026-10-24 (0.2.0).
  - Plan 004 renamed the project, added the profile builder, the wheel catalog, the
    built-in symbols and a diagnostic log (`logs\app.log` in the data folder); its
    Milestone was accepted on 2026-11-07 (0.3.0, tagged `v0.3.0`).
  - Plan 005 (in progress) fixes the startup quit on Steam installs with many languages
    and adds per-profile icons and labels, the Customize window and the Logitech G923
    (Xbox) profile. It comes from a contributor's fork and waits for its Milestone.
  - For development, the environment variable `FH6BIF_DATA_DIR` makes the app keep its
    state and backups in another folder instead of `%LOCALAPPDATA%\fh6-button-icons-fix`.
- Decided stack for the tool: C# / .NET 10 LTS and WPF, published as a self-contained
  single-file exe. The solution has a Core library, the WPF app and xUnit tests. There is
  no CLI (decided in plan 002).
  The user prefers Windows-native technology over Python.
- Do not treat as implemented anything that is only in plans, docs or the README roadmap.
- The project was called `forza6-g29-icons` until plan 001 and `fh6-wheel-icons` until
  plan 004, which renamed it to `fh6-button-icons-fix`. The local folder may still use
  an older name. Old paths and names in `_legacy/`, `plans/done/`, past `CHANGELOG.md`
  entries and older notes are history.

## Language

- Everything in the project is written in English: code, comments, docs, UI text,
  plans, commit messages, templates. There are no translated docs.
- In the chat, answer in the language the user usually writes in. When that is not clear,
  default to Portuguese (pt-BR).

## Environment and commands

- The solution is `fh6-button-icons-fix.slnx`: `src/Fh6ButtonIconsFix.Core`,
  `src/Fh6ButtonIconsFix.App` (WPF, exe `fh6-button-icons-fix`) and
  `tests/Fh6ButtonIconsFix.Core.Tests` (xUnit). The version is in `Directory.Build.props`.
- Build: `dotnet build -c Release` (warnings are errors).
- Test: `dotnet test -c Release`.
- Publish the exe:
  `dotnet publish src/Fh6ButtonIconsFix.App -p:PublishProfile=win-x64 -o <folder>`. For a
  test build, add `-p:Version=<version>-test-<plan>`.
- Builds are published straight into a folder named after the version, never as a loose
  exe or a zip: `releases/test/fh6-button-icons-fix-<version>-test-<plan>/` for test
  builds and `releases/fh6-button-icons-fix-X.Y.Z/` for releases.
- Legacy tools are local only and used for reference and in-game tests:
  - Build scripts in `_legacy/work/*.py` run with `.venv\Scripts\python`, which has
    Pillow, texture2ddecoder, pytest and ruff. `.venv` was created under the old folder
    name. If it fails after the rename, recreate it with `python -m venv .venv` and
    `pip install pillow texture2ddecoder`.
  - Each `_legacy/outputs/<build>/Gerenciar-Teste.ps1 -Acao Verificar|Instalar|Restaurar`
    checks, installs or restores that build in the game folder.
- The user's game install (Microsoft Store / Xbox app) is
  `D:\JOGOS\MICROSOFT\Forza Horizon 6\Content`.

## Modes and workflow

- Planning: read the relevant code and documents, and before registering the plan,
  settle with the user every possible question and decision: solution, scope, behaviour,
  visible text, accepted risks. The plan must then be executable up to the Milestone
  without further questions. Do not implement before this is settled.
- Execution: register the plan, then run its phases continuously up to the Milestone in
  incremental changes. Update progress and run the planned validations, without asking
  for plan approval or intermediate sign-offs.
- Review: inspect code, diffs and acceptance criteria read-only; report problems without
  fixing files on your own initiative.
- Agree on the mode with the user when ambiguity changes what the task allows.
- Present decisions and questions as interactive questions with the available options
  (the client's question tool), marking the recommended one, instead of only listing
  them in prose.
- The plan is the historical record of decisions and the checklist of technical checks
  and of the Milestone. It is not presented for approval before execution.
- Relevant changes of scope, architecture or contracts that come up during execution and
  were not decided in planning require asking the user before doing the affected part.
- After implementing and technically validating a delivery:
  - Update the affected docs and record notable changes.
  - Build the test executable in its version folder under `releases/test/` (see
    Versioning).
  - Present the final Milestone with its path, for the user's own validation, including
    checks on Windows and in the game when needed.
  - The plan is only complete after explicit acceptance of the Milestone.
- Do not commit without explicit, specific authorization for that commit. Push and pull
  follow the GitHub section.

### In-game test rounds

- The game can only be checked by the user. During diagnostic or test rounds the agent
  may close the game (`Stop-Process -Name forzahorizon6`) and install a test build
  without asking each time. The user then reports the result, usually with a screenshot.
- Every build installed in the game must:
  - keep the original files backed up;
  - check SHA-256 hashes before and after installing;
  - refuse to run while the game is open;
  - roll back on failure.
- When a check fails, change one variable at a time. Colour-only triggers are a cheap way
  to learn whether a XAML condition matches.

## Subagent delegation

- The main agent acts as orchestrator: it defines and edits contracts, plans and
  documentation, splits the work into tasks, reviews the results and runs the final
  validations.
- Implementation is delegated to subagents chosen by complexity:
  - Haiku for mechanical, well-bounded tasks: point fixes, renames, simple tests,
    checks.
  - Sonnet for tasks that need reasoning about the code: components, integration,
    diagnosing failures.
- Each delegated task has a closed scope:
  - the goal;
  - the files that may be changed;
  - the contracts and conventions to follow;
  - what must not be touched;
  - a verifiable completion criterion.

  Subagents do not decide scope, architecture or contracts, do not edit plans or docs,
  and do not commit.
- The orchestrator reviews the diff of each task before moving on. Changes outside the
  requested scope are discarded and the task is redone.

## Plans

- Keep active plans in `plans/` and completed ones in `plans/done/`. Name new plans
  `NNN-descriptive-name.md`, for example `002-dotnet-tool.md`. The numeric ID is
  sequential, permanent and never reused; it does not express priority.
- Before creating a plan, check the IDs in `plans/` and `plans/done/` to pick the next
  free one.
- Start each plan with `Status`, `Priority` (Critical, High, Medium or Low) and
  `Created on`. Fill in `Completed on` only after acceptance. Change priority through the
  metadata, without renaming the file or creating subfolders.
- Each plan is self-contained. It records:
  - the goal and the context;
  - the decisions taken with the user;
  - the scope and the desired state;
  - risks, assumptions and the validation strategy.
- Split the execution into numbered phases, in execution order, with verifiable tasks
  and an objective technical completion criterion the agent can check. Tick tasks only
  after confirming they were done.
- After registering the plan, run the phases continuously, without intermediate sign-off
  pauses. Do not move to the next phase before meeting the current phase's criterion.
- Keep a single `Milestone — User validation` section, always the last section of the
  file. It holds the checklist of the user's functional and manual checks, their results
  and the explicit acceptance. Only the user can validate and approve these checks.
- After a rejection or requested adjustments:
  - Record the results and pending items in the same Milestone.
  - Add numbered corrective phases right before it, keeping completed phases and the
    validation history.
  - Run the fixes and return to the same Milestone; do not create another Milestone or
    a new plan for the same delivery.
- Fixes within the plan's scope need no consultation. New functionality, a material
  architectural decision, a relevant new risk or a wider scope require asking the user
  and updating the plan before doing the affected part.
- If a real blocker has no authorized solution, or technical validation is not possible,
  record the evidence and ask for a decision. Do not fabricate results or proceed as if
  approved.
- Only after explicit acceptance of every applicable Milestone check:
  1. Record `Completed on` and set `Status: Completed`.
  2. Move the plan to `plans/done/`, keeping its ID and name.

  Finishing the technical phases does not complete the plan.
- Keep the plan updated with the real technical state. Do not record conversation
  history, instructions to the next agent, or copies of these rules.

## Game patching contracts

The research behind these rules is in `docs/research-notes.md`; the process is in
`docs/how-it-works.md`.

- **No game data in the repository.** Never commit game archives, XAML, textures or
  string tables. Patches are always built from the user's own install.
- **Only three game files are replaced:**
  - `media/UI.zip`;
  - `media/UI/Textures/Data_Bound/WheelIcons.zip`;
  - `media/UI/Textures/HiRes/Data_Bound/WheelIcons.zip`.

  Nothing new is added to the install.
- **Safety:**
  - Back up the originals before the first change.
  - Verify SHA-256 hashes against known original or patched states.
  - Refuse to touch the files while the game is running.
  - Roll back on any failure.
  - If an installed file matches no known hash (game update, file repair), stop and
    report.
- **ZIP layout:**
  - Keep the original entry order and append new entries at the end.
  - Every CRC must be valid.
  - Every entry's data must start on a 4096-byte boundary.
  - Only the intended entries may differ.
  - `UI.zip` keeps its original size and every entry's data offset: the game quits at
    startup when this archive changes size (Steam build, 2026-12-04).
- **XAML:**
  - Edited files stay pure ASCII with no BOM, using character references such as
    `&#xE3;`.
  - Compare localized text only after folding it to ASCII with the game's
    `StringSubstitutionConverter`.
  - A trigger cannot override a property set locally on an element.
- **Textures:** `.swatchbin` with a 140-byte `burG` header, BC7, one mip level.
  - Small prompts use the root entry and large prompts the `Medium/` entry, at the
    game's sizes (HiRes: 50 and 100 px).
  - Art has no thin outlines.
  - Slightly rough edges on small menu prompts are an accepted limitation.
- **Accepted limitations:**
  - Only one wheel profile can be active at a time, because the UI does not see the
    device's VID/PID.
  - The Settings list matches Device 1 only.
  - A game update or file verification removes the patch.
- The Forza FAQ forbids modifying game files. The README keeps a disclaimer and the tool
  never hides that it modifies them.

## Architecture and contracts

- Keep the game-file logic (reading, patching, verifying, installing, restoring) in the
  Core library, testable without the game. The WPF app is a thin front end over Core.
- Wheel profiles are data contributed by the community and must not require code
  changes to add a wheel. The profile format is a public contract, documented in
  `docs/profile-format.md`; breaking it needs a new `formatVersion`.
- Do not add parallel features, replace the architecture or rewrite whole modules when a
  limited change solves the task.

## Quality and naming

- Follow the conventions of the existing code. Use clear names and consistent
  vocabulary for the same concepts. Keep responsibilities well defined.
- Prefer simple, explicit code; avoid duplication and abstractions without a concrete
  benefit.
- Use comments to explain non-obvious decisions and context, not to repeat the code.

## UI layout stability

- Elements must not move while the player interacts. Changing the selection, the
  state or a status must not shift other elements or change card heights when it can
  be avoided.
  - Put state tags and indicators in places that already have room, such as a card
    header next to its label, instead of adding or removing a line.
  - Give rows whose content comes and goes a fixed height, or reserve their space
    (`Visibility.Hidden`, not `Collapsed`).
  - Keep button labels short so that paired actions fit side by side. The status text
    carries the details, such as the profile name.
- When a layout change cannot avoid moving elements, say so when presenting it.
- Check layout changes with screenshots of the states the change affects, at the default
  window size, and compare the positions between them.

## Documentation, sources and governance

- Update the directly affected documentation, and keep permanent technical knowledge
  separate from transient conversation context.
- **Research docs are part of every step.**
  - Each new finding, test result or decision about the game goes into
    `docs/research-notes.md` in the same step: findings, validation status, open
    issues, builds.
  - Changes to the process go into `docs/how-it-works.md`.
  - Fix outdated statements as soon as they are found. Nothing learned may live only in
    the chat.
- Code and configuration describe the implemented state. `docs/product.md` guides
  product scope. The approved plan defines the delivery in progress.
- This `AGENTS.md` defines agent behaviour and process. Do not turn suggestions or open
  decisions in the docs into confirmed contracts.
- Identify conflicts between sources before working on the affected part. Do not assume
  the docs describe the code faithfully.
- Keep common rules in this root file. `CLAUDE.md` only imports this file; do not
  duplicate rules elsewhere.
- Use Markdown in UTF-8.

## Tests and validation

- Create or update tests for every testable behaviour change. Define the needed
  infrastructure in the plan when it does not exist yet.
- Treat tests as behaviour contracts. Investigate failures before changing a test; never
  adjust expectations only to make it pass.
- Test behaviour and contracts, not internal details.
  - Core tests use synthetic archives and textures, never real game files.
- Distinguish automated checks from manual and in-game tests, and record what could not
  be validated.
- A delivery is not complete without meeting the applicable criteria and the user's
  explicit acceptance in the final Milestone. Do not commit after a failed validation.

## Compatibility and data protection

- The user's game install is user data. Never leave it in an unknown state: every write
  must be verifiable and reversible.
- Destructive changes to the user's files or to public contracts (such as the profile
  format) require an explicit decision before execution.
- Preserve the user's pending changes, including untracked files such as `_legacy/`. Do
  not discard them or include them in a delivery without checking the authorized scope.

## Versioning, changelog and commits

- The version is declared in the .NET project files once plan 002 creates them. No
  version exists before that; the first release is 0.1.0.
- Before each delivery commit, bump the version:
  - PATCH for fixes, refactoring, docs or maintenance;
  - MINOR for compatible features;
  - MAJOR for external breaking changes that require adaptation.

  Adding a wheel profile is a MINOR change.
- Test builds for a Milestone do not reuse a published version. They use the next
  version with a `-test-<plan>` suffix, for example `0.2.0-test-004`, applied only to that
  build, and go to `releases/test/fh6-button-icons-fix-<version>-test-<plan>/`.
- Record notable changes in `CHANGELOG.md`, under `## [Unreleased]` while working.
- Before the delivery commit, close the release as `## [version] - YYYY-MM-DD`, with the
  declared version and local date, newest first.
- Describe the effect of the changes for people. Do not copy commit messages or use
  vague descriptions.
- Use only the categories that apply, never empty ones: `Added`, `Changed`,
  `Deprecated`, `Removed`, `Fixed`, `Security`.
- Use Conventional Commits in English: `<type>(<optional scope>): <description>`.
  - Usual types: `feat`, `fix`, `docs`, `style`, `refactor`, `test` and `chore`.
  - Use `!` or `BREAKING CHANGE:` only for a confirmed external break.
- Before asking for commit authorization, review the delivery's changes and present the
  proposed message, with each distinct change on its own line in the full format.
- After authorization, prepare the version and release, run the final validations, and
  make only the authorized commit. Commit authorization does not authorize a push.

## GitHub

- Never run `git push` or `git pull` on your own initiative. Pushing happens only when a
  release is published, after the user approves that publication. The approval is valid
  once and does not cover later pushes.
- Do not ask the user whether to push; they decide when.
- The repository is `github.com/marinsgabriel1997/fh6-button-icons-fix`. The user creates it
  on GitHub before the first release.

## Publishing releases

- Publish with the GitHub CLI (`gh`), and only versions already closed in
  `CHANGELOG.md`, from the delivery commit already on `origin/main`.
- Tag the delivery commit with an annotated tag
  (`git tag -a vX.Y.Z -m "fh6-button-icons-fix X.Y.Z"`) and push it with
  `git push origin vX.Y.Z`. Published tags are never moved, deleted or reused; a mistake
  in a published version is fixed in a new version.
- Build the release executable from the tagged commit with a clean working tree, straight
  into `releases/fh6-button-icons-fix-X.Y.Z/` (ignored by git). The folder holds the exe
  and the files shipped next to it (`profiles/`, `symbols/`, `catalog.json`).
- GitHub needs a single file per asset, so the uploaded asset is that folder zipped as
  `fh6-button-icons-fix-X.Y.Z-win-x64.zip`, created only for the upload.
- Attach the executable and `SHA256SUMS.txt`, one `<sha256>  <file>` line per asset
  (`sha256sum` format).
- Release title: `fh6-button-icons-fix X.Y.Z`.
  - Notes: the content of the `## [X.Y.Z]` section of `CHANGELOG.md` without its heading.
    The first public release (0.3.0) was the exception: its notes introduced the tool,
    because its changelog compared it with versions nobody had downloaded.
  - When there is a previous tag, follow it with
    `**Changes:** https://github.com/marinsgabriel1997/fh6-button-icons-fix/compare/vPREVIOUS...vX.Y.Z`.
- Create the release as a draft
  (`gh release create vX.Y.Z <assets> --draft --verify-tag --title "fh6-button-icons-fix X.Y.Z" --notes-file <notes>`),
  show the link to the user, and publish only after acceptance with
  `gh release edit vX.Y.Z --draft=false --latest`.
- Versions with a suffix (`-beta.1`, `-rc.1`) are published with `--prerelease` and
  without `--latest`.

## Situational references

| Document | When to read it |
| --- | --- |
| `docs/product.md` | Before changing scope, architecture, profiles or the launcher flow; update it when a delivery changes features, modules or dependencies. |
| `docs/research-notes.md` | Before touching anything that reads or patches game files, and after every in-game test (record the result). |
| `docs/profile-format.md` | Before changing profile loading or validation, or adding a wheel profile. |
| `docs/how-it-works.md` | Before implementing a step of the patch pipeline, and when writing contributor guidance for new wheels. |
| `CONTRIBUTING.md` | Before changing the contributor workflow, the profile authoring steps or the build commands; keep it in sync with `docs/profile-format.md`. |
| `docs/product.md` § Visual identity | Before changing the window, colours, logo or user-facing texts. |
| `plans/` | At the start of a session: the active plan holds the delivery in progress and its Milestone. |

- Read only the sources the task needs. When an approved specialised document is
  created, add it here with an explicit trigger for reading it.
