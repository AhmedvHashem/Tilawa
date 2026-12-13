# Tilawa agent instructions

@.ai/README.md
@setup/SETUP.md

## Workspace and permissions

- Make source edits and run Git on macOS. Mutagen mirrors them to the `TilawaBuild` copies on Windows and Ubuntu, which are never edited.
- Exception: a change confined to `Tilawa/windowsApp`/`windowsTests` or `Tilawa/linuxApp`/`linuxTests` may be made by a T3 Code thread on that machine, in a worktree of its `Tilawa` clone from `origin/main`, and lands through a PR. See [Working through T3 Code](setup/SETUP.md#working-through-t3-code).
- Agents may install or reinstall Tilawa and modify, replace, uninstall or delete older installed versions without asking again when needed for development or testing. This applies to local and remote development machines, test devices, emulators and simulators. Preserve user data unless separately authorized to clear it.
- Never commit `mutagen.yml` or development signing certificates (`.pfx`).

## Verification

- Use the [setup runners](setup/SETUP.md#2-daily-iteration-workflow) for local and remote checks. From macOS, `./setup/remote.sh` builds and tests Windows and Ubuntu together after flushing Mutagen.
- The runners rebuild the native bridges when `Tilawa/shared` changed since their last core build; pass the core flag to force it.
- For visual changes, [capture both remote desktops](setup/SETUP.md#open-and-capture-the-remote-apps-from-macos) and review the Windows and Linux apps.

## Generated files and content

- Edit `design/tokens.json` and regenerate the platform outputs. Never hand-edit `design/windows/TilawaTokens.xaml` or `design/linux/style*.css`.
- Run `python3 Tilawa/scripts/check_content.py` after changing bundled Quran data and before opening any PR.
