@.ai/PRODUCT.md
@.ai/TECH.md

## Multi-platform development workflow

See [setup/SETUP.md](setup/SETUP.md) for machine bootstrap and sync details.

- **Tilawa installations:** Agents may install or reinstall Tilawa and modify, replace, uninstall, or delete older installed versions without asking again when needed for development or testing. This applies to local and remote development machines, test devices, emulators, and simulators. Preserve user data unless separately authorized to clear it.
- **Single source of truth (macOS):** macOS (Apple Silicon) is the primary development machine and owns Git. Source files sync one-way (`one-way-replica` via Mutagen, configured in gitignored `mutagen.yml`) to Windows (`x64`) and Ubuntu (`x64`, 26.04+). Do not make lasting source edits on Windows or Ubuntu while one-way sync is active.
- **Use the `setup/` runners for local and remote verification:**
  - macOS: `./setup/dev-mac.sh` (`--core`, `--no-test`, `--tokens`, `--smoke`, `--build-only`)
  - Windows (`x64`): `.\setup\dev-win.ps1` (`-Core`, `-NoTest`, `-Smoke`, `-BuildOnly`)
  - Ubuntu (`x64`, 26.04+): `./setup/dev-linux.sh` (`--core`, `--no-test`, `--smoke`, `--flatpak`, `--flatpak-smoke`, `--build-only`)
- **Shared core changes (`Tilawa/shared`):** Rebuild native bridges with `--core` / `-Core`. Because `Tilawa.Core` uses a fixed dev version (`0.2.0`), always evict the cached `tilawa.core` package from the global NuGet cache after `:shared:packNuget` (handled automatically by `dev-win.ps1 -Core` and `dev-linux.sh --core`).
- **Design tokens (`design/tokens.json`):** Edit `design/tokens.json` and regenerate outputs via `python3 Tilawa/scripts/generate_tokens.py` (or `./setup/dev-mac.sh --tokens`). Never hand-edit generated `design/windows/TilawaTokens.xaml` or `design/linux/style*.css`.
- **Content integrity:** Run `python3 Tilawa/scripts/check_content.py` after any change touching bundled Quran data or before opening a PR.
- **Remote Windows/Ubuntu builds over SSH:** Run builds, Gradle tests, `InteropSmoke`, and Linux `--flatpak-smoke` headlessly over SSH from macOS. On Windows, SSH runs in headless Session 0—build/test over SSH, and launch the live WinUI app inside the interactive Windows/RDP session for visual and audio review.
- **Remote screenshots over SSH:** `./setup/screenshots.sh` (`windows`, `linux`, `--wait SECONDS`) builds the current sources, opens the Windows and Linux apps on their signed-in desktops and copies a full-screen and an app-window PNG for each into gitignored `build/screenshots/`. Use it to check a visual change on both ports from macOS. Both desktops must be signed in and unlocked; Ubuntu needs the one-time screenshot grant in [setup/SETUP.md](setup/SETUP.md).
- **Keep local configs out of Git:** Never commit `mutagen.yml` or development signing certificates (`.pfx`).
