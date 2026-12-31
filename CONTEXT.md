# Fabio's Windows Remixer: context for new sessions

One small Windows 11 app (C# 5, WPF, .NET Framework 4.8, no packages) that speeds up Windows and replaces parts of its look. Made for Fabio's Lenovo T490, used for gaming.

## Ship an update
1. Edit the code, raise `AssemblyVersion` and `AssemblyFileVersion` in `Core.cs`, push to `main`.
2. GitHub Actions (`build.yml`) builds it on Windows, runs it, and publishes a release with `FabiosWindowsRemixer.exe` and `latest.txt` (version and SHA-256).
3. The installed app checks `latest.txt` when it opens, shows "Downloading update…", swaps its own file in place and restarts.

Versions are major.minor.bugfix: fixes raise the last number, new features the middle one, a redesign or breaking change the first.

No version bump means no release. Screenshots from the last run on real Windows are on the `ci-shots` branch.

## Files
- `Core.cs`: tweaks (each saves the old value first, so Undo restores it), startup apps, closing apps, Windows calls.
- `Main.cs`: entry point, colours and control styles (`Ui`), the main window.
- `Bars.cs`: `--bars` process with the Dock and top bar.
- `Shell.cs`: style options (`Opt`), Start menu, quick settings, calendar, Windows key hook.
- `Icons.cs`: the one icon set (`Glyph`, 24 px grid, same rounded line) and the animated Windows logo (`WinLogo`).
- `Files.cs`: `--files` window, plus the shared window frame.
- `Update.cs`: the updater.

## What Fabio wants
- Everything off until he turns it on. Switches act at once and can be undone.
- Calm, Apple-like look: System Settings style sidebar with coloured icon tiles, soft glass cards, segmented controls, system-blue default. Simple and not confusing.
- Window buttons are our own icons: a dash, two squares and an X on the right. No Mac traffic lights.
- Idle memory (Dock plus guard) under 20 MB and the main window under 40 MB, counted as private working set like Task Manager. `Ui.Rest` and `Native.Trim` do that, and every window draws without the graphics chip.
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
Memory on Fabio's T490: Dock 15.6 MB plus guard 0.7 MB when idle, main window 5 to 11 MB sitting open and 20 MB at most while clicking through pages. Drawing without the graphics chip cut that from 57 MB.

`test.ps1` runs on GitHub's machine for every push and covers: switches on and off, admin switches, removing a built-in app, Dock, taskbar at the bottom edge, Files, Start and search, Windows key, Win+A, Win+S, Win+E, Undo, the Dock being killed, and Uninstall. Read `result.txt` and the pictures on the `ci-shots` branch.

Checked by hand on the T490: every page, Dock, Start, search, quick settings, calendar, Files, moving the volume and brightness sliders, power mode on and off.

Good to know:
- `ItemTemplate` must not use a bare `ContentPresenter`: it nests itself until the app crashes. That was why Files stayed blank.
- WPF `Toggle()` from UI Automation doesn't raise `Click`, so tests have to really click a switch.
- Undo and Uninstall don't cover the Startup apps switches, the Dark mode switch or removed built-in apps. Removed apps have "Get it back" on the Debloat page.
- The 1 GB browser limit is a Chrome and Edge policy. Opera has no such policy. Other programs' own windows can't be restyled, only their title bar colour.
- Auto update proven on the T490: 1.1.0 to 1.1.1 to 1.1.2 to 1.1.3, the last one with the Dock running. For about a minute after a release the app may still say "Up to date"; reopen it a bit later.
- Installed at `C:\Users\T490\FabiosWindowsRemixer\FabiosWindowsRemixer.exe` and pinned to the taskbar. The old 1.0 is in the Recycle Bin.
- A session in the Claude desktop app sees its own private copy of most of HKCU, and so does an app started from it. To test the real settings, open the app with `explorer.exe <path>` or from its pin.
