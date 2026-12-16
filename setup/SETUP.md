# Multi-Platform Dev Setup (`macOS` + `Windows` + `Ubuntu`)

The setup connects an Apple Silicon Mac to Windows x64 and Ubuntu x64 (26.04+) build hosts.

Gradle runs the build on **JDK 26**. CI installs it directly. The setup scripts supply a bootstrap JDK to launch the wrapper. If Gradle cannot find JDK 26 locally, it downloads Temurin into the Gradle user home on the first build. Android still targets Java 11 bytecode.

## Scripts in this directory

| File | Purpose |
|---|---|
| `setup.sh` | Auto-detects the OS and runs the matching setup script (macOS, Ubuntu, or Windows Git Bash). |
| `setup-mac.sh` | Idempotent macOS Apple Silicon bootstrap (Xcode check, Homebrew, bootstrap JDK 21, Python 3, Mutagen). |
| `setup-ubuntu.sh` | Idempotent Ubuntu 26.04+ `x64` bootstrap (apt deps, GTK 4/libadwaita, GStreamer, bootstrap JDK 21, .NET 10, Flatpak GNOME 51, OpenSSH). |
| `setup-windows.ps1` | Idempotent Windows `x64` bootstrap (Git, bootstrap JDK 21, .NET 10, Python 3 via `winget`, plus Developer Mode / RDP / OpenSSH checks). |
| `dev-mac.sh` | Fast macOS build/run loop (`--core`, `--no-test`, `--tokens`, `--smoke`, `--build-only`, `--attach`). |
| `dev-win.ps1` | Fast Windows unpackaged Debug loop (`-Core`, `-NoTest`, `-Smoke`, `-BuildOnly`, `-Attach`). |
| `dev-linux.sh` | Fast Ubuntu native + Flatpak loop (`--core`, `--no-test`, `--smoke`, `--flatpak`, `--flatpak-smoke`, `--deb`, `--rpm`, `--build-only`, `--attach`). |
| `remote.sh` | From macOS: flushes Mutagen, then builds and tests on Windows and Ubuntu at once over SSH (`windows`, `linux`, plus `dev-linux.sh` flags). |
| `screenshots.sh` | From macOS: builds, opens and captures the macOS, Windows and Linux apps on their signed-in desktops (`mac`, `windows`, `linux`, `--wait`). Runs `screenshot-mac.sh` locally and `screenshot-windows.ps1` / `screenshot-linux.py` on the remotes. |

All setup scripts check each component before installing and are safe to re-run. All `dev-*` runners launch the app **detached** so your terminal returns immediately (pass `--attach` / `-Attach` to keep logs attached to the terminal).

---

## 1. One-time machine setup

### Networking & remote access
1. Put all three machines on the same LAN or **Tailscale** so they have stable hostnames (for example `win-dev` and `ubuntu-dev`).
2. Copy your macOS SSH public key to Windows and Ubuntu and add host entries to `~/.ssh/config`.
3. Install **Windows App** (Microsoft RDP client) on macOS to view and hear the Windows and Ubuntu apps with audio forwarding:
   - **Windows:** *Settings → System → Remote Desktop* (and *For developers → Developer Mode*).
   - **Ubuntu:** *Settings → System → Remote Desktop → Desktop Sharing*.

### Bootstrap each machine
- **macOS:**
  ```bash
  chmod +x setup/*.sh
  ./setup/setup.sh
  ```
- **Ubuntu 26.04 (`x64`):**
  ```bash
  chmod +x setup/*.sh
  ./setup/setup.sh
  ```
- **Windows (`x64`):**
  - Fresh PowerShell (before Git Bash is installed):
    ```powershell
    .\setup\setup-windows.ps1
    ```
  - Or from Git Bash:
    ```bash
    ./setup/setup.sh
    ```
  - If OpenSSH Server is not yet enabled, run in an elevated PowerShell:
    ```powershell
    Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0
    Start-Service sshd
    Set-Service -Name sshd -StartupType Automatic
    ```

### Configure one-way live sync from macOS (Mutagen)
From the repository root on macOS:
```bash
cp mutagen.yml.example mutagen.yml
# Edit mutagen.yml with your SSH hostnames and remote checkout paths
mutagen project start
```

`mutagen.yml` is gitignored and uses `one-way-replica`:
- Edits, renames, and deletions on macOS mirror immediately to Windows and Ubuntu with zero merge conflicts.
- Only build inputs sync. Docs, design boards, Apple and Android sources, `.git` and `local.properties` stay on macOS. Windows gets no `linuxApp`, and Ubuntu gets no `windowsApp`.
- Build directories (`build/`, `bin/`, `obj/`, `.gradle/`, `.kotlin/`) are excluded, so each OS keeps its own native build outputs. A path added to the ignores later is left on the remote, so delete it there by hand.
- One-way sync can overwrite remote edits.

---

## 2. Daily iteration workflow

Run each command from the repository root on the indicated host. For an interactive launch, omit the build-only flag and run the script in a desktop session.

| Host | Build without launching | InteropSmoke | Rebuild shared core |
|---|---|---|---|
| macOS | `./setup/dev-mac.sh --build-only` | `./setup/dev-mac.sh --smoke` | `--core` |
| Windows x64 | `.\setup\dev-win.ps1 -BuildOnly` | `.\setup\dev-win.ps1 -Smoke` | `-Core` |
| Ubuntu x64 26.04+ | `./setup/dev-linux.sh --build-only` | `./setup/dev-linux.sh --smoke` | `--core` |

The macOS build-only runner also runs the Swift feature tests in `Tilawa/macosApp/Tests`. Use `--no-test` for a compile-only iteration.

### Shared KMP core edit (`Tilawa/shared`)

Append the core flag to the build or smoke command to rebuild the native bridge and run the host’s Kotlin tests. For rapid iteration, `--no-test` or `-NoTest` skips tests. Each runner also turns the core flag on by itself when a file under `Tilawa/shared/src`, `shared/build.gradle.kts` or `gradle/libs.versions.toml` is newer than its last core build, so a forgotten flag never runs an old core.

On Ubuntu, run `./setup/dev-linux.sh --flatpak-smoke` for the headless Flatpak and MPRIS check.

The macOS runner exports the local Swift package to `Tilawa/shared/build/SwiftPackage/Release` before SwiftPM resolves it. iOS runs `:shared:embedSwiftExportForXcode` directly from Xcode. The minimum versions are macOS 15 and iOS 18. Run `:shared:packNuget` on Windows or Linux. Applying the NuGet generator on macOS would also export its C# bridge through Swift Export.

Both Apple apps build Sentry from source through `SentrySPM`. If a macOS build reports duplicate Sentry declarations after switching from the binary SDK, check the “previous definition” path. If it points into an old `Sentry.framework` in SwiftPM’s build products, run `(cd Tilawa/macosApp && swift package clean)` once before rebuilding.

### Design token edit (`design/tokens.json`)
Regenerate the platform outputs on macOS.

```bash
python3 Tilawa/scripts/generate_tokens.py
```

To regenerate and build together, run `./setup/dev-mac.sh --tokens`. Mutagen mirrors the generated XAML and CSS automatically.

### Android UI iteration without an emulator (apksim)
For UI and catalog changes, run the debug APK directly on macOS with the Android CLI's experimental `apksim` (API 37, no VM or emulator boot, about 20 s to first frame):

```bash
(cd Tilawa && ./gradlew :androidApp:assembleDebug -q)
ANDROID_CLI_APKSIM=1 android apksim -- Tilawa/androidApp/build/outputs/apk/debug/androidApp-debug.apk
```

The command stays attached and prints the app log, and closing the window exits it. Run `android update` first, because older CLIs lack the command. The first run downloads a runtime of about 600 MB once. `apksim` has no system UI, a fixed UTC clock and no intents to other apps, and `android layout` does not work in it, though `android screen capture` does. Use an emulator (`android emulator start Pixel_10`) for media notifications, background playback, audio focus and anything else that needs the full system.

### Mobile release builds from macOS

Run from the repository root. Keep signing credentials outside Git. Use the public client DSN from the matching Sentry project in `ahmed-hashem`. Omitting the DSN disables remote diagnostics and hides the consent prompt. Leave it unset for automated tests.

**Android** uses `SENTRY_DSN_ANDROID` for `tilawa-android`. Set `RELEASE_STORE_FILE` to the absolute path of the Play upload keystore and supply `RELEASE_STORE_PASSWORD`, `RELEASE_KEY_ALIAS` and `RELEASE_KEY_PASSWORD` in the build environment. Without the keystore the build produces unsigned artifacts. Set `TILAWA_VERSION_CODE` and `TILAWA_VERSION_NAME` for each release.

```sh
(cd Tilawa && ./gradlew :androidApp:assembleRelease :androidApp:bundleRelease)
```

Keep the APK, AAB and matching `mapping/release/mapping.txt` under `Tilawa/androidApp/build/outputs` together for symbolication. Run instrumentation on a disposable emulator. Gradle's connected test teardown can uninstall the app and erase its sandbox on a connected phone.

**iOS** uses `SENTRY_DSN_IOS` for `tilawa-ios`. Pass the public DSN as a build setting so the archive includes it in `SentryDSN`.

```sh
xcodebuild -project Tilawa/iosApp/iosApp.xcodeproj -scheme iosApp \
  -configuration Release -destination 'generic/platform=iOS' \
  -archivePath "$HOME/Library/Developer/Xcode/Archives/Tilawa-$(date +%Y%m%d-%H%M%S).xcarchive" \
  SENTRY_DSN_IOS="$SENTRY_DSN_IOS" archive
```

Keep the archive and its dSYMs. Use Organizer to validate distribution signing before TestFlight. A successful development-signed archive alone does not verify distribution.

### Build and check Windows and Ubuntu from macOS
```bash
./setup/remote.sh                          # build and test both machines at once
./setup/remote.sh --core                   # also rebuild the shared core and run its tests
./setup/remote.sh --smoke                  # InteropSmoke on both
./setup/remote.sh linux --flatpak-smoke    # one machine; Linux-only flags need the linux target
```
The script flushes Mutagen first and refuses to build if the flush fails, so the machines never build stale sources. Hosts and remote checkouts come from `mutagen.yml`. Output from both machines is prefixed `[windows]` or `[linux]`, the full logs land in gitignored `build/logs/`, and the script fails if either build fails. `--build-only` is implied, since nothing can open a window over SSH.

### Working through T3 Code
T3 Code links the Windows and Ubuntu machines, and on each it runs inside the signed-in desktop session, not SSH's Session 0. Each machine therefore has two Tilawa trees with separate jobs:

| Tree | Job | Edits |
|---|---|---|
| `TilawaBuild` (Mutagen copy) | Check a macOS change on Windows and Ubuntu with `remote.sh` and `screenshots.sh` | Never; Mutagen overwrites it |
| `Tilawa` (git clone, the machine's T3 project) | A change confined to `windowsApp`/`windowsTests` or `linuxApp`/`linuxTests`, made by a T3 thread on that machine | In a worktree from `origin/main`, landing through a PR |

Shared core, macOS, design token, content and documentation changes start on macOS. Run several port changes at once as T3 threads on their own machines, each in its own worktree, rather than as agents sharing the macOS checkout. A thread on the Windows machine can open, drive and capture the WinUI app directly.

The Windows and Ubuntu projects pull `main` automatically and open new threads in a worktree. Each machine's T3 project has buttons for the runners. They live in T3's project settings, not in this repository, so update this table when you change one.

| Machine | Button | Command |
|---|---|---|
| macOS | Run macOS | `./setup/dev-mac.sh` |
| macOS | Run macOS (+Core) | `./setup/dev-mac.sh --core` |
| macOS | Check All Platforms | `./setup/dev-mac.sh --build-only && ./setup/remote.sh` |
| macOS | Remote (+Core) | `./setup/remote.sh --core` |
| macOS | Build Windows | `./setup/remote.sh windows` |
| macOS | Build Linux | `./setup/remote.sh linux` |
| macOS | Smoke Remotes | `./setup/remote.sh --smoke` |
| macOS | Linux Flatpak Smoke | `./setup/remote.sh linux --flatpak-smoke` |
| macOS | Screenshots | `./setup/screenshots.sh` |
| macOS | Check Content | `python3 Tilawa/scripts/check_content.py` |
| macOS | Regen Tokens | `python3 Tilawa/scripts/generate_tokens.py` |
| Windows | Run Windows | `powershell -NoProfile -ExecutionPolicy Bypass -File setup/dev-win.ps1` |
| Windows | Run Windows (+Core) | The same, with `-Core` |
| Windows | Smoke Windows | The same, with `-Smoke` |
| Ubuntu | Run Linux | `./setup/dev-linux.sh` |
| Ubuntu | Run Linux (+Core) | `./setup/dev-linux.sh --core` |
| Ubuntu | Run Flatpak | `./setup/dev-linux.sh --flatpak` |
| Ubuntu | Flatpak Smoke | `./setup/dev-linux.sh --core --flatpak-smoke` |

### Open and capture the apps from macOS
```bash
./setup/screenshots.sh                    # macOS, Windows and Linux
./setup/screenshots.sh mac                # macOS only
./setup/screenshots.sh linux --wait 15    # one machine; wait longer before capturing
```
For each machine the script flushes Mutagen (for remote targets), builds the current sources with the `dev-*` runner, quits any running Tilawa (it runs as one instance, so a running build would only show its own window), opens the new build on the signed-in desktop and waits `--wait` seconds (default 10) for the catalog. It saves two PNGs per target into gitignored `build/screenshots/` on macOS:

| File | Contents |
|---|---|
| `mac-full.png`, `windows-full.png`, `linux-full.png` | The desktop display showing the app (all displays on Linux) |
| `mac-app.png`, `windows-app.png`, `linux-app.png` | The Tilawa window alone, at its physical pixel size |

Remote hosts and paths come from the `windows` and `ubuntu` sessions in `mutagen.yml`; running `mac` alone does not require Mutagen. The app stays open afterwards.

How each side reaches the desktop:
- **macOS** (`screenshot-mac.sh`): checks Screen Recording permission (`CGPreflightScreenCaptureAccess`), builds and opens `Tilawa.app` through `dev-mac.sh`, brings the window to the front, finds its `CGWindowID` and display bounds via CoreGraphics, and runs `screencapture -x -R` (that display) and `screencapture -x -o -l` (window without drop shadow).
- **Windows** (`screenshot-windows.ps1`, `win-capture/`): SSH runs in Session 0, which has no desktop. The script builds `setup/win-capture/WinCapture.csproj`, starts TilawaWindows, then runs itself with `-Capture` as *Interactive* scheduled tasks in the signed-in user's session, removing both tasks afterwards. Before capturing, it pulses display/input wake (`SetThreadExecutionState` and a zero-delta `SendInput`), restores and raises Tilawa above other windows, captures the window (`DWMWA_EXTENDED_FRAME_BOUNDS` crop) and its monitor via `Windows.Graphics.Capture`, and samples the client interior with up to 3 retries so an idle/blank DWM swapchain fails cleanly instead of writing a black PNG. Headless screenshot hosts should keep AC display sleep disabled (`powercfg /change monitor-timeout-ac 0`).
- **Ubuntu** (`screenshot-linux.py`): it takes `WAYLAND_DISPLAY` and the session bus from the systemd user manager, launches through `dev-linux.sh`, captures the screen through the screenshot portal (`org.freedesktop.portal.Screenshot`, non-interactive) and records the focused window, which is Tilawa just after launch, through Mutter's screencast API and a one-frame GStreamer `pipewiresrc` pipeline. The window frame arrives inside a screen-sized transparent buffer, so the script crops it to the window's opaque area.

Requirements:
- A user signed in on each desktop, at the console or over RDP, with the screen unlocked. A locked or signed-out desktop has nothing to capture.
- **macOS, once:** grant Screen Recording permission to your terminal or T3 Code in *System Settings → Privacy & Security → Screen & System Audio Recording*. Without it `screenshot-mac.sh` stops before calling `screencapture`.
- **Ubuntu, once:** GNOME asks before an unsandboxed process takes a screenshot, and over SSH nobody can answer. Grant it in the portal's permission store from an SSH shell:
  ```bash
  export DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/$(id -u)/bus
  gdbus call --session --dest org.freedesktop.impl.portal.PermissionStore \
    --object-path /org/freedesktop/impl/portal/PermissionStore \
    --method org.freedesktop.impl.portal.PermissionStore.SetPermission screenshot true screenshot '' "['yes']"
  ```
  This lets any unsandboxed process in that session take silent screenshots. Revoke it with `--method org.freedesktop.impl.portal.PermissionStore.DeletePermission screenshot screenshot ''`. Without it `screenshot-linux.py` stops before asking, because an unanswered *Allow Apps to Take Screenshots?* dialog blocks the portal until the portal services restart (`systemctl --user restart xdg-desktop-portal xdg-desktop-portal-gnome`).

---

## 3. Platform notes & gotchas

- **Local NuGet cache** — Each checkout restores packages into `Tilawa/build/nuget-packages`. The Windows and Linux runners evict only `tilawa.core` before each build because the generated package keeps version `0.2.0`. For manual restores after rebuilding the core, remove that subdirectory first. If you set `NUGET_PACKAGES`, use a separate absolute path per checkout. It overrides the default for both NuGet and the runners.
- **Ubuntu 26.04 native vs. Flatpak:** Ubuntu 26.04 ships GTK 4.20+ and libadwaita 1.8+, so `dev-linux.sh` runs directly via `dotnet run` for instant UI iteration. Use `--flatpak` or `--flatpak-smoke` before PRs/releases to match CI and the GNOME 51 Flatpak runtime.
- **Windows SSH vs. interactive GUI:** Debug builds run unpackaged (`WindowsPackageType=None`). Windows OpenSSH sessions run headlessly (Session 0), so use SSH for `-BuildOnly`, `-Smoke`, and Gradle tests, and run `.\setup\dev-win.ps1` inside your RDP desktop session to inspect the live WinUI window and audio. `./setup/screenshots.sh windows` opens the build on the signed-in desktop from macOS without an RDP terminal, and a T3 Code thread on the Windows machine already runs in that session.
- **Mutagen needs `cmd.exe` as the Windows SSH shell:** Mutagen 0.18 cannot install its agent when Windows OpenSSH's default shell is PowerShell. In an elevated PowerShell, run `Set-ItemProperty HKLM:\SOFTWARE\OpenSSH -Name DefaultShell -Value C:\Windows\System32\cmd.exe`. The `ssh … "powershell -File …"` commands above work under either shell.
- **Verify sync:** `mutagen sync list` should show `Watching for changes` for both sessions. `mutagen sync flush --all` blocks until both are current. A file created on macOS should appear on Ubuntu and Windows within about 2 seconds.
