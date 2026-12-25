# Multi-Platform Dev Setup (`macOS` + `Windows` + `Ubuntu`)

Start a task on any Apple Silicon Mac, Windows x64 or Ubuntu x64 (26.04+) development host. Keep edits and Git on that host until the task is finished. Use a separate Git worktree for each simultaneous task. Each host can build its own desktop app and send its worktree to the other two for native builds and tests.

All targets use [Kotlin Toolchain 0.15.0](../Tilawa/toolchain/README.md). The wrappers download the CLI and a Java 25 runtime on first use. The setup scripts provide Java for Kotlin/Native. Android packaging uses the toolchain's internally managed Gradle distribution. There is no project Gradle wrapper or build script.

## Directory guide

Run commands from the repository root. Platform installers live in `setup/bootstrap/`.

| Task | Entry point |
|---|---|
| Install prerequisites | `./setup/setup.sh` on macOS, Ubuntu or Git Bash. Use `.\setup\bootstrap\setup-windows.ps1` in PowerShell. |
| Build, sync, capture or clean a worktree | `python3 setup/workspace.py --help` (use `python` on Windows) |
| Build and launch on this desktop | `./setup/dev-mac.sh`, `./setup/dev-linux.sh` or `.\setup\dev-win.ps1`. Use `--attach` or `-Attach` to keep the terminal attached. |

| Location under `setup/` | Contents |
|---|---|
| [bootstrap/](bootstrap/) | Platform installers and the checksum-verified Mutagen installer for Windows and Ubuntu. The installers check existing components before installing. |
| [capture/](capture/) | Desktop screenshot scripts and the Windows [WinCapture](capture/win-capture/) helper. |
| [packaging/](packaging/) | macOS bundling and signing, Windows MSIX and Velopack installers, and Linux Flatpak, DEB and RPM packages. |
| [publishing/](publishing/) | [build-linux-repos.sh](publishing/build-linux-repos.sh) generates signed APT and DNF repositories from published DEB and RPM packages. |
| [build_host.py](build_host.py) | Worker run locally or sent over SSH before the first sync. Keep it self-contained. |
| [test_workspace.py](test_workspace.py) | Offline tests for the workspace runner. Run `python3 -m unittest discover -s setup`. |

---

## 1. One-time machine setup

### Networking & remote access
1. Put all three machines on the same LAN or **Tailscale** so they have stable hostnames (for example `win-dev` and `ubuntu-dev`).
2. Set up key-based SSH from each host to both peers. Exchange public keys only. Enable Remote Login on the Mac. Use the signed-in desktop user for each SSH destination. Verify each direction with `ssh -o BatchMode=yes ALIAS hostname` before running a build.
3. Install **Windows App** (Microsoft RDP client) on macOS to view and hear the Windows and Ubuntu apps with audio forwarding:
   - **Windows:** *Settings → System → Remote Desktop* (and *For developers → Developer Mode*).
   - **Ubuntu:** *Settings → System → Remote Desktop → Desktop Sharing*.

### Bootstrap each machine
- **macOS:**
  ```bash
  ./setup/setup.sh
  ```
- **Ubuntu 26.04 (`x64`):**
  ```bash
  ./setup/setup.sh
  ```
- **Windows (`x64`):**
  - Fresh PowerShell (before Git Bash is installed):
    ```powershell
    .\setup\bootstrap\setup-windows.ps1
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

### Configure the three hosts

Install Git, Python 3.9+ (`python` on Windows, `python3` on macOS and Ubuntu), OpenSSH and Mutagen on each machine. The setup scripts install Mutagen via Homebrew on macOS or in `~/.local/bin` on the other two. The runner also looks there when SSH has a minimal PATH. For Windows, keep Git for Windows installed with its SSH client. Verify that each host can run its own native runner before using it remotely.

Give each machine a full Tilawa Git clone. Use SSH aliases `tilawa-mac`, `tilawa-windows` and `tilawa-linux`, or map targets to your own aliases in **one file per user**, `~/.config/tilawa/hosts.json` (`%USERPROFILE%\.config\tilawa\hosts.json` on Windows). Only peers need entries. For example, on Ubuntu:

```json
{"mac":"my-mac","windows":"my-pc"}
```

Run `python3 setup/workspace.py sync` in the checkout to verify both peers without building. On Windows use `python setup/workspace.py sync`. New worktrees inherit the host settings. No per-worktree configuration or manual session creation is needed. Use a fresh Windows worktree based on the revision containing `.gitattributes` so older CRLF copies of Unix scripts cannot reach the Mac or Ubuntu.

---

## 2. Daily iteration workflow

Run each command from the repository root on the indicated host. For an interactive launch, omit the build-only flag and run the script in a desktop session.

| Host | Build without launching | InteropSmoke | Rebuild shared core |
|---|---|---|---|
| macOS | `./setup/dev-mac.sh --build-only` | `./setup/dev-mac.sh --smoke` | `--core` |
| Windows x64 | `.\setup\dev-win.ps1 -BuildOnly` | `.\setup\dev-win.ps1 -Smoke` | `-Core` |
| Ubuntu x64 26.04+ | `./setup/dev-linux.sh --build-only` | `./setup/dev-linux.sh --smoke` | `--core` |

The macOS build-only runner also runs the Swift feature tests in `Tilawa/macosApp/Tests`. Use `--no-test` for a compile-only iteration.

For Linux packages, use `python3 setup/workspace.py build linux --deb`, `--rpm` or `--flatpak` with one format per run. Existing Ubuntu hosts need the `rpm` package for `rpmbuild`. Re-run `./setup/setup.sh` on Ubuntu to install missing prerequisites.

### Shared KMP core edit (`Tilawa/shared`)

Append the core flag to the build or smoke command to rebuild the native bridge and run the host’s Kotlin tests. For rapid iteration, `--no-test` or `-NoTest` skips tests. The runners check the shared sources, build definitions, version catalog and toolchain files for changes. Force a core rebuild after deleting inputs.

On Ubuntu, run `./setup/dev-linux.sh --flatpak-smoke` for the headless Flatpak and MPRIS check.

The macOS runner uses `exportSwiftPackage` to generate `Tilawa/shared/build/SwiftPackage/Release` for SwiftPM. Xcode runs `embedSwiftExportForXcode` for every configuration and optimizes the bridge for Release. The minimum versions are macOS 15 and iOS 18. On Windows and Linux, `packNuget` generates the local `Tilawa.Core` package. The C# bridge is confined to these targets.

For optimized desktop bridges run `python3 setup/workspace.py build all --release-core --smoke`. This forces a native rebuild with optimization on each host. The desktop release workflow sets `TILAWA_RELEASE=true` and forces a core build. Xcode selects optimization automatically for Release. A normal `--core` rebuild switches back to a faster development link with debug information. With `TILAWA_RELEASE=true` the runners rebuild a development-linked core. The macOS, Windows, DEB and RPM packaging scripts refuse one, and the Linux `--deb`, `--rpm` and `--flatpak` options build an optimized core first.

Both Apple apps build Sentry from source through `SentrySPM`. If a macOS build reports duplicate Sentry declarations after switching from the binary SDK, check the “previous definition” path. If it points into an old `Sentry.framework` in SwiftPM’s build products, run `(cd Tilawa/macosApp && swift package clean)` once before rebuilding.

### Desktop packaging and publishing

- **macOS** — [package-mac.sh](packaging/package-mac.sh) builds the release bundle. Development builds and previews use [sign-mac.sh](packaging/sign-mac.sh) for ad hoc signing. Production releases use the same script with a Developer ID before notarization.
- **Windows** — The [desktop release workflow](../.github/workflows/desktop-release.yml) runs [package-windows-velopack.ps1](packaging/package-windows-velopack.ps1) for the standalone installer and [package-windows-msix.ps1](packaging/package-windows-msix.ps1) for signed MSIX packages.
- **Linux** — The development runner calls [package-linux-flatpak.sh](packaging/package-linux-flatpak.sh), [package-linux-deb.sh](packaging/package-linux-deb.sh) or [package-linux-rpm.sh](packaging/package-linux-rpm.sh) for the requested format. The [update feed workflow](../.github/workflows/publish-update-feeds.yml) downloads published packages and rebuilds the repositories separately.

### Design token edit (`design/tokens.json`)
Regenerate the platform outputs in the task worktree.

```bash
python3 Tilawa/scripts/generate_tokens.py
```

On macOS, to regenerate and build together, run `./setup/dev-mac.sh --tokens`. Mutagen mirrors the generated XAML and CSS automatically.

### Android build and tests

Install the Android SDK command-line tools (24.0 or latest) and platform 37.0. Set `ANDROID_HOME` to the SDK directory. Build and test with the toolchain from `Tilawa/`.

```sh
./kotlin build -m androidApp
./kotlin test -m androidApp
```

The debug APK is `Tilawa/build/tasks/_androidApp_buildAndroidDebug/gradle-project-debug.apk`. Kotlin Toolchain 0.15.0 has no Android lint or device tests, so a script runs the SDK's lint and builds the device suite. Run it from the repository root.

```sh
python3 setup/dev-android.py lint instrumentation
```

The debug APK uses `com.hashem.tilawa`. The instrumentation APK includes its own app under `com.hashem.tilawa.test`, with separate storage. Install only the instrumentation APK to run the device suite. Select a connected device first, or an emulator if no device is attached.

```sh
adb -s "$SERIAL" install -r -t Tilawa/androidApp/build/androidApp-instrumentation.apk
adb -s "$SERIAL" shell am instrument -w com.hashem.tilawa.test/androidx.test.runner.AndroidJUnitRunner
```

### Android UI iteration without an emulator (apksim)
For UI and catalog changes, run the debug APK directly on macOS with the Android CLI's experimental `apksim` (API 37, no VM or emulator boot, about 20 s to first frame):

```bash
(cd Tilawa && ./kotlin build -m androidApp)
ANDROID_CLI_APKSIM=1 android apksim -- Tilawa/build/tasks/_androidApp_buildAndroidDebug/gradle-project-debug.apk
```

The command stays attached and prints the app log, and closing the window exits it. Run `android update` first, because older CLIs lack the command. The first run downloads a runtime of about 600 MB once. `apksim` has no system UI, a fixed UTC clock and no intents to other apps, and `android layout` does not work in it, though `android screen capture` does. Use an emulator (`android emulator start Pixel_10`) for media notifications, background playback, audio focus and anything else that needs the full system.

### Mobile release builds from macOS

Run from the repository root. Keep signing credentials outside Git. Use the public client DSN from the matching Sentry project in `ahmed-hashem`. Omitting the DSN disables remote diagnostics and hides the consent prompt. Leave it unset for automated tests.

**Android** uses `SENTRY_DSN_ANDROID` for `tilawa-android`. Set `versionCode` and `versionName` in [module.yaml](../Tilawa/androidApp/module.yaml) for each release. To sign, create `Tilawa/androidApp/keystore.properties` with the Play upload key. Git and the workspace sync ignore this file. Without it the toolchain prints a warning and produces unsigned artifacts.

```properties
storeFile=/absolute/path/to/upload.jks
storePassword=...
keyAlias=...
keyPassword=...
```

Build the APK and the Play bundle from `Tilawa/`.

```sh
./kotlin build -m androidApp -v release
./kotlin package -m androidApp
```

| Artifact | Output under `Tilawa/build/tasks/` | R8 mapping in the same folder |
|---|---|---|
| APK | `_androidApp_buildAndroidRelease/gradle-project-release.apk` (`-release-unsigned.apk` without a key) | `gradle-project/build/_androidApp/outputs/mapping/release/mapping.txt` |
| AAB | `_androidApp_bundleAndroid/gradle-project-release.aab` | `gradle-project/build/_androidApp/outputs/mapping/release/mapping.txt` |

Each artifact has its own R8 run. Keep each one with its mapping for symbolication, and copy both out before the next build.

**iOS** uses `SENTRY_DSN_IOS` for `tilawa-ios`. Pass the public DSN as a build setting so the archive includes it in `SentryDSN`.

```sh
xcodebuild -project Tilawa/iosApp/iosApp.xcodeproj -scheme iosApp \
  -configuration Release -destination 'generic/platform=iOS' \
  -archivePath "$HOME/Library/Developer/Xcode/Archives/Tilawa-$(date +%Y%m%d-%H%M%S).xcarchive" \
  SENTRY_DSN_IOS="$SENTRY_DSN_IOS" archive
```

Keep the archive and its dSYMs. Use Organizer to validate distribution signing before TestFlight. A successful development-signed archive alone does not verify distribution.

### Build from any worktree

Use `python` in place of `python3` on Windows. Run commands from the task worktree root.

```sh
python3 setup/workspace.py build                      # the other two desktops
python3 setup/workspace.py build all --core           # local and remote apps plus shared tests
python3 setup/workspace.py build mac windows --smoke  # selected targets, local or remote
python3 setup/workspace.py build linux --flatpak-smoke
python3 setup/workspace.py screenshots                # all three desktops
python3 setup/workspace.py clean                      # retire this worktree's remote copies
python3 setup/workspace.py prune                      # retire copies for removed worktrees
```

`ubuntu` aliases `linux`. Desktop builds run in parallel and return failure if any target fails. They use the existing native runners with build-only behavior, or run InteropSmoke with `--smoke`. Use `--no-test` to skip tests while iterating. Linux packaging options require the Linux target alone. Local-only checks do not require a network connection to the other hosts. Mobile workflows are separate. For Apple targets use Xcode on the Mac.

On first use, each remote gets a one-way Mutagen session and a private `~/.tilawa-build/<source-OS>-<hash>/src` tree. The hash identifies the originating machine and absolute worktree path, independent of the branch name. Only `Tilawa/`, `setup/` and `design/` inputs sync. Git metadata, local properties, signing files and build outputs stay local. Never put secrets in the source tree. Each target's session is flushed and checked for errors before building. Logs go to `build/logs/<target>.log` in the originating worktree. Shared dependency downloads can be cached across tasks, while NuGet packages containing the checkout-specific native core stay separate.

Remove worktrees normally after finishing a task. The next remote command on that host automatically prunes sessions and marked remote copies for missing worktree paths. Run `clean` before reusing a path or changing host aliases. If a target is offline or Windows still has a binary open, retry cleanup once available. Cleanup never removes the source worktree. For troubleshooting, run `mutagen sync list --label-selector tilawa=worktree`.

### Working through T3 Code

Choose a linked development machine for each task. Start a thread in a new worktree from the updated remote `main` of that clone (`origin/main` or `upstream/main`). Finish and submit the PR from that same worktree. Multiple threads can build simultaneously, including against the same remote host. Only edit the Git checkout. A build mirror has no Git history and is overwritten by Mutagen.

T3 project buttons live outside Git. Set their working directory to the active worktree. Use the following shortcuts on any host, substituting `python` on Windows. The native run buttons below launch directly on that desktop.

| Machine | Button | Command |
|---|---|---|
| All | Check All Desktops | `python3 setup/workspace.py build all` |
| All | Remote (+Core) | `python3 setup/workspace.py build --core` |
| All | Smoke Remotes | `python3 setup/workspace.py build --smoke` |
| All | Screenshots | `python3 setup/workspace.py screenshots` |
| All | Check Content | `python3 Tilawa/scripts/check_content.py` |
| All | Regen Tokens | `python3 Tilawa/scripts/generate_tokens.py` |
| macOS | Run macOS | `./setup/dev-mac.sh` |
| macOS | Run macOS (+Core) | `./setup/dev-mac.sh --core` |
| Windows | Run Windows | `powershell -NoProfile -ExecutionPolicy Bypass -File setup/dev-win.ps1` |
| Windows | Run Windows (+Core) | The same, with `-Core` |
| Windows | Smoke Windows | The same, with `-Smoke` |
| Ubuntu | Run Linux | `./setup/dev-linux.sh` |
| Ubuntu | Run Linux (+Core) | `./setup/dev-linux.sh --core` |
| Ubuntu | Run Flatpak | `./setup/dev-linux.sh --flatpak` |
| Ubuntu | Flatpak Smoke | `./setup/dev-linux.sh --core --flatpak-smoke` |

### Open and capture the apps

```sh
python3 setup/workspace.py screenshots
python3 setup/workspace.py screenshots mac
python3 setup/workspace.py screenshots linux --wait 15
```

Screenshot jobs queue per target desktop, including requests from other development hosts. Flatpak installs use the same lock. Coordinate manual launches and UI automation separately because they can still interrupt a capture.

For each machine the script flushes Mutagen (for remote targets), builds the current sources with the `dev-*` runner, quits any running Tilawa (it runs as one instance, so a running build would only show its own window), opens the new build on the signed-in desktop and waits `--wait` seconds (default 10) for the catalog. It saves two PNGs per target into gitignored `build/screenshots/` in the originating worktree:

| File | Contents |
|---|---|
| `mac-full.png`, `windows-full.png`, `linux-full.png` | The desktop display showing the app (all displays on Linux) |
| `mac-app.png`, `windows-app.png`, `linux-app.png` | The Tilawa window alone, at its physical pixel size |

The app stays open afterwards. For remote macOS captures, the SSH process also needs access to the desktop and Screen Recording permission. A denied permission fails that target.

The platform scripts in [capture/](capture/) reach each desktop as follows.
- **macOS** (`screenshot-mac.sh`): checks Screen Recording permission (`CGPreflightScreenCaptureAccess`), builds and opens `Tilawa.app` through `dev-mac.sh`, brings the window to the front, finds its `CGWindowID` and display bounds via CoreGraphics, and runs `screencapture -x -R` (that display) and `screencapture -x -o -l` (window without drop shadow).
- **Windows** (`screenshot-windows.ps1`, `win-capture/`): SSH runs in Session 0, which has no desktop. The script builds `setup/capture/win-capture/WinCapture.csproj`, starts TilawaWindows, then runs itself with `-Capture` as *Interactive* scheduled tasks in the signed-in user's session, removing both tasks afterwards. Before capturing, it pulses display/input wake (`SetThreadExecutionState` and a zero-delta `SendInput`), restores and raises Tilawa above other windows, captures the window (`DWMWA_EXTENDED_FRAME_BOUNDS` crop) and its monitor via `Windows.Graphics.Capture`, and samples the client interior with up to 3 retries so an idle/blank DWM swapchain fails cleanly instead of writing a black PNG. Headless screenshot hosts should keep AC display sleep disabled (`powercfg /change monitor-timeout-ac 0`).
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
- **Windows SSH vs. interactive GUI:** Debug builds run unpackaged (`WindowsPackageType=None`). Windows OpenSSH sessions run headlessly (Session 0), so use SSH for `-BuildOnly`, `-Smoke`, and Kotlin tests, and run `.\setup\dev-win.ps1` inside your RDP desktop session to inspect the live WinUI window and audio. `python3 setup/workspace.py screenshots windows` opens the build on the signed-in desktop from another host without an RDP terminal, and a T3 Code thread on the Windows machine already runs in that session.
- **Mutagen needs `cmd.exe` as the Windows SSH shell:** Mutagen 0.18 cannot install its agent when Windows OpenSSH's default shell is PowerShell. In an elevated PowerShell, run `Set-ItemProperty HKLM:\SOFTWARE\OpenSSH -Name DefaultShell -Value C:\Windows\System32\cmd.exe`. The `ssh … "powershell -File …"` commands above work under either shell.
- **Windows as source** — Git checks out Unix scripts with LF endings via `.gitattributes`. The remote runner restores executable permissions on Unix targets. If Git for Windows is installed in its default location, the runner uses its SSH client to avoid hangs with redirected output.
