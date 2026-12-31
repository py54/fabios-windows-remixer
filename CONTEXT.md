# Fabio's Windows Remixer: context for new sessions

One small Windows 11 app (C# 5, WPF, .NET Framework 4.8, no packages) that speeds up Windows and replaces parts of its look. Made for Fabio's Lenovo T490, used for gaming.

## Ship an update
1. Edit the code, raise `AssemblyVersion` and `AssemblyFileVersion` in `Core.cs`, push to `main`.
2. GitHub Actions (`build.yml`) builds it on Windows, runs it, and publishes a release with `FabiosWindowsRemixer.exe` and `latest.txt` (version and SHA-256).
3. The installed app checks `latest.txt` when it opens, shows "Downloading update…", swaps its own file in place and restarts.

No version bump means no release. Screenshots from the last run on real Windows are on the `ci-shots` branch.

## Files
- `Core.cs`: tweaks (each saves the old value first, so Undo restores it), startup apps, closing apps, Windows calls.
- `Main.cs`: entry point, colours and control styles (`Ui`), the main window.
- `Bars.cs`: `--bars` process with the Dock and top bar.
- `Shell.cs`: style options (`Opt`), Start menu, quick settings, calendar, Windows key hook.
- `Files.cs`: `--files` window, plus the shared window frame.
- `Update.cs`: the updater.

## What Fabio wants
- Everything off until he turns it on. Switches act at once and can be undone.
- Smooth, polished glass bubble look with normal Windows minimise, maximise and close buttons. Simple and not confusing.
- Custom replacements in place of Windows ones. The Windows taskbar must stay hidden at the bottom edge while the Dock is on.
- Must stay pinnable to the taskbar: keep the same file path and don't set an app ID.
- Uninstall must put the whole PC back to normal. Never leave the taskbar hidden, even after a crash.
- Light on memory and processes. Free tools only.

## Rules
- Never send fake key presses or run long UI scripts on Fabio's PC without asking first. One was cut off halfway on 31 Dec 2026: the Windows key stayed down and the taskbar stayed invisible.
- C# 5 only (built with the compiler that ships with Windows).
- Never weaken Defender, Windows Update or Memory Integrity.
- Anything new that changes Windows goes in as a `Tweak` so Undo covers it.

## Where things stand (31 Dec 2026)
1.1.0 builds with csc.exe without errors. It is **not pushed or released yet**. See `LASTWORKDONE.md` for the next steps.

Seen working on Fabio's T490 (1920x1080): the upgrade from 1.0, main window (Speed page), Dock, top bar, calendar, quick settings (both sliders showed a value, moving them was not tried). The taskbar never showed during 80 stops along the bottom edge.

Written and built, never run: `--uninstall [--quiet]` (undoes every tweak, removes the settings, deletes the exe), the entry in Windows "Installed apps", `--guard <pid>` (gives the taskbar back if the Dock is killed), the drawn Windows logo on Start, names on the top bar buttons.

Not seen working yet: Start menu, app search, Windows key, Win+E, Win+S, Win+A, Files app, moving the sliders, power mode, switches and Undo, the whole update path, `test.ps1`, the GitHub workflow.

Undo and Uninstall don't cover the Startup apps switches or the Dark mode switch. Those are plain Windows settings with no saved old value.
