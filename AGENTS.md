# Tilawa agent instructions

@.ai/README.md
@setup/SETUP.md

## Workspace and permissions

- Make source edits and run Git on macOS. Mutagen mirrors them to the `TilawaBuild` copies on Windows and Ubuntu, which are never edited.
- Exception: a change confined to `Tilawa/windowsApp`/`windowsTests` or `Tilawa/linuxApp`/`linuxTests` may be made by a T3 Code thread on that machine, in a worktree of its `Tilawa` clone from `origin/main`, and lands through a PR. See [Working through T3 Code](setup/SETUP.md#working-through-t3-code).
- Agents may install or reinstall Tilawa and modify, replace, uninstall or delete older installed versions without asking again when needed for development or testing. This applies to local and remote development machines, test devices, emulators and simulators. Preserve user data unless separately authorized to clear it.
- Never commit `mutagen.yml` or development signing certificates (`.pfx`).

## Verification

- For Android and iOS, always check for connected physical devices first and run the latest build on them. Do not start an emulator or simulator when a physical device for that platform is connected.
- Use the [setup runners](setup/SETUP.md#2-daily-iteration-workflow) for local and remote checks. From macOS, `./setup/remote.sh` builds and tests Windows and Ubuntu together after flushing Mutagen.
- The runners rebuild the native bridges when `Tilawa/shared` changed since their last core build; pass the core flag to force it.
- For visual changes, [capture the desktop apps](setup/SETUP.md#open-and-capture-the-apps-from-macos) and review macOS, Windows and Linux.
- After any app edit, run the real app, test the change and show the user screenshots in the same turn. A clean build alone is not enough to report back on. Screen Recording is denied to the agent on macOS, so capture in-process (`cacheDisplay` with a temporary env-var hook, glass drawn flat) and remove the hook afterwards. Show the PNGs inline. If a capture truly can't be made, say so instead of skipping it.
- After any macOS UI automation, restore the user's `AppleLanguages`, `accent` and `appearance`. See [Safety rules](.ai/verification/driving-apps.md#safety-rules).
- When driving the apps with automation, match controls by exact name so a click can't change the user's library, and bind the harness to the PID it launched. Platform recipes: [driving the desktop apps](.ai/verification/driving-apps.md) and [Android emulator testing](.ai/verification/android-testing.md).

## Memory

- Save agent memory in `.ai/memory/`, one fact per Markdown file with a short name and description, not in a tool's private memory directory, so every agent shares it. Link a new file from `.ai/README.md` when it adds a topic.

## Over-engineering warnings

- When a request could over-complicate or over-engineer the codebase, open the reply with a large, highlighted warning (for example a `> ## ⚠️ OVER-ENGINEERING WARNING` blockquote) naming the risk and the simpler option. Then do what was asked unless told otherwise. Skip the banner for simple requests.

## Generated files and content

- Edit `design/tokens.json` and regenerate the platform outputs. Never hand-edit `design/windows/TilawaTokens.xaml` or `design/linux/style*.css`.
- Run `python3 Tilawa/scripts/check_content.py` after changing bundled Quran data and before opening any PR.
