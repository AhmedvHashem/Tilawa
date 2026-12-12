# Tilawa agent instructions

@.ai/README.md
@setup/SETUP.md

## Workspace and permissions

- Make source edits and run Git on macOS.
- Agents may install or reinstall Tilawa and modify, replace, uninstall or delete older installed versions without asking again when needed for development or testing. This applies to local and remote development machines, test devices, emulators and simulators. Preserve user data unless separately authorized to clear it.
- Never commit `mutagen.yml` or development signing certificates (`.pfx`).

## Verification

- Use the [setup runners](setup/SETUP.md#2-daily-iteration-workflow) for local and remote checks. Run Windows and Ubuntu builds, Gradle tests and smoke checks over SSH from macOS.
- Rebuild native bridges after changes to `Tilawa/shared`.
- For visual changes, [capture both remote desktops](setup/SETUP.md#open-and-capture-the-remote-apps-from-macos) and review the Windows and Linux apps.

## Generated files and content

- Edit `design/tokens.json` and regenerate the platform outputs. Never hand-edit `design/windows/TilawaTokens.xaml` or `design/linux/style*.css`.
- Run `python3 Tilawa/scripts/check_content.py` after changing bundled Quran data and before opening any PR.
