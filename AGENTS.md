# Tilawa agent instructions

@.ai/README.md
@setup/SETUP.md

## Workspace and permissions

- Start and finish a task on its original Mac, Windows or Ubuntu host. Edit any platform and run Git in that host's Tilawa checkout. Give concurrent tasks separate worktrees from the latest remote `main` and land changes through PRs. See [Working through T3 Code](setup/SETUP.md#working-through-t3-code).
- Never edit a remote build copy under `~/.tilawa-build/`. Run checks from the task worktree. Mutagen mirrors each worktree to separate build directories.
- When needed for development or testing, agents may install, modify, replace, uninstall or reinstall Tilawa without asking again. This includes clearing Tilawa’s app data, resetting the app and performing a clean reinstall. These permissions apply to local and remote development machines, test devices, emulators and simulators.
- Never commit local sync configuration or development signing certificates (`.pfx`).

## Verification

- For Android and iOS, always check for connected physical devices first and run the latest build on them. Do not start an emulator or simulator when a physical device for that platform is connected and usable. If the device is locked or unreachable, use an emulator or simulator and keep going instead of waiting.
- On the development Mac, use [`apksim` for Android app UI checks](.ai/memory/android-ui-simulator.md) when no physical Android device is connected. Reserve the emulator for tests beyond the app UI.
- Use the [setup runners](setup/SETUP.md#2-daily-iteration-workflow). Run `python3 setup/workspace.py build all` for all desktops or omit `all` for just the two remotes. Use `python` on Windows. The runner flushes only this worktree's target sessions.
- The runners rebuild the native bridges when `Tilawa/shared` changed since their last core build; pass the core flag to force it.
- For visual changes, [capture the desktop apps](setup/SETUP.md#open-and-capture-the-apps) with `python3 setup/workspace.py screenshots` and review macOS, Windows and Linux. Coordinate manual UI work with other tasks on that desktop.
- After any app edit, run the real app, test the change and show the user screenshots in the same turn. A clean build alone is not enough to report back on. Screen Recording is denied to the agent on macOS, so capture in-process (`cacheDisplay` with a temporary env-var hook, glass drawn flat) and remove the hook afterwards. Show the PNGs inline. If a capture truly can't be made, say so instead of skipping it.
- After any macOS UI automation, restore the user's `AppleLanguages`, `accent` and `appearance`. See [Safety rules](.ai/verification/driving-apps.md#safety-rules).
- When driving the apps with automation, match controls by exact name so a click can't change the user's library, and bind the harness to the PID it launched. See [driving the desktop apps](.ai/verification/driving-apps.md).

## Memory

- Save agent memory in `.ai/memory/`, one fact per Markdown file with a short name and description, not in a tool's private memory directory, so every agent shares it. Link a new file from `.ai/README.md` when it adds a topic.

## Over-engineering warnings

- When a request could over-complicate or over-engineer the codebase, open the reply with a large, highlighted warning (for example a `> ## ⚠️ OVER-ENGINEERING WARNING` blockquote) naming the risk and the simpler option. Then do what was asked unless told otherwise. Skip the banner for simple requests.

## Generated files and content

- Edit `design/tokens.json` and regenerate the platform outputs. Never hand-edit `Tilawa/windowsApp/Themes/TilawaTokens.xaml` or `Tilawa/linuxApp/style.css`.
- Run `python3 Tilawa/scripts/check_content.py` after changing bundled Quran data and before opening any PR.
