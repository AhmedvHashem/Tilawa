# Release installs after major changes

After every major change, install the release version on every platform and leave each app open for the user to test: macOS, iOS, Android, Ubuntu, the Windows VM and the physical Windows host too. The user asked for this on 2026-12-27, after the reader review fixes. A clean build or a debug run alone does not finish such a change.

What worked on 2026-12-27, from the Mac:

- **Smoke first.** Run `workspace.py build --smoke` before packaging. It is the only check that loads the live catalog on Windows and Linux. Skipping it put a hanging 0.3.4 on three machines on 2026-12-28.
- **Version.** Use one above the newest tag. The Windows build reads the public update feed, so a lower version offers the published release over the test build.
- **macOS.** `TILAWA_RELEASE=true ./setup/dev-mac.sh --build-only --core`, then `package-mac.sh` and `sign-mac.sh` with `-`, copy `Tilawa.app` to `/Applications` and open it.
- **Windows.** `workspace.py build windows --release-core`, then `package-windows-velopack.ps1` in the VM's build copy with `%USERPROFILE%\.dotnet\tools` on the path for `vpk`. Copy the same `Setup.exe` to the physical host. On each machine run it with `--silent` as an Interactive scheduled task, because SSH has no desktop and an existing install otherwise waits at a Repair dialog, then start `%LOCALAPPDATA%\com.hashem.Tilawa\current\TilawaWindows.exe` the same way. The physical PC can need about two minutes to install.
- **Ubuntu.** `workspace.py build linux --flatpak` installs the Flatpak. Quit the running instance and start the new one with `systemd-run --user flatpak run com.hashem.Tilawa`.
- **Android.** `./kotlin build -m androidApp -v release` gives an unsigned APK when there is no upload key. Align it and sign it with the debug keystore for a local install.
- **iOS.** `xcodebuild -configuration Release`. The simulator build needs `ONLY_ACTIVE_ARCH=YES ARCHS=arm64`, because the shared core has no x86_64 simulator slice.
