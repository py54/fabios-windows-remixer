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
- `test.ps1` with `test-speed.ps1` `test-full.ps1` and `test-files.ps1`: the tests. GitHub runs them in two halves (`PART` = app or files) side by side.
- `Files.cs`: `--files` window, plus the shared window frame.
- `Update.cs`: the updater.

## What Fabio wants
- Everything off until he turns it on. Switches act at once and can be undone.
- Calm, Apple-like look: System Settings style sidebar with coloured icon tiles, soft glass cards, segmented controls, system-blue default. Simple and not confusing.
- Window buttons are our own icons: a dash, two squares and an X on the right. No Mac traffic lights.
- Speed comes before a low number for the Dock (about 31 MB): Start is made ahead of time and only shown. The Dock is never trimmed while in use, because loading it back made the Windows button lag. The main window stays under 40 MB, counted as private working set like Task Manager. `Ui.Rest` and `Native.Trim` do that, and every window draws without the graphics chip.
- Custom replacements in place of Windows ones. The Windows taskbar must stay hidden at the bottom edge while the Dock is on.
- Must stay pinnable to the taskbar: keep the same file path and don't set an app ID.
- Uninstall must put the whole PC back to normal. Never leave the taskbar hidden, even after a crash.
- Light on memory and processes. Free tools only.

## Rules
- Never send fake key presses or run long UI scripts on Fabio's PC without asking first. One was cut off halfway on 31 Dec 2026: the Windows key stayed down and the taskbar stayed invisible.
- C# 5 only (built with the compiler that ships with Windows).
- Never weaken Defender, Windows Update or Memory Integrity.
- Anything new that changes Windows goes in as a `Tweak` so Undo covers it.

## Where things stand (31 Dec 2026, version 1.2.2)
- Start opens in about 65 ms on GitHub's machine (1.1.3 took about 350 to 420 ms). No fade or slide on pop-ups: measured, each frame is costly without the graphics chip.
- Files: path you can click or type, This PC with free space, sorting, picture view, search inside folders, drag and drop, undo for rename and move, new text file, ZIP, Open with, Properties, Terminal, Quick access pins, live refresh, and the full Windows menu under "More options". It has no tabs and no preview pane. Undo doesn't cover delete (use the Recycle Bin) or copy.
- Speed page starts with "Free up memory": other accounts still signed in, open apps, startup apps, restart.
- The Dock checks for updates 2 minutes after it starts and every 3 hours, and restarts itself. Not during full-screen games or while the main window is open.
- Full screen: a Windows event tells the Dock at once that another window is in front, so it leaves and returns in under 50 ms. A maximised window with a title bar is not full screen. An update waits until no window fills the screen.
- Tried and dropped, measured on GitHub: drawing with the graphics chip (slower there, never tried on a real one), reusing file rows, rougher Dock icons while moving.
- The app never touches Roblox (no reading, changing or closing of the game by itself), so there is nothing to get banned for. Keep it that way.

Always test on GitHub, never on Fabio's PC. Pictures and `result.txt` are on the `ci-shots-app` and `ci-shots-files` branches. To test without releasing, push a branch and start the workflow by hand; only `main` releases.

Good to know:
- GitHub's machine always runs as admin, Fabio's PC doesn't. Check anything that asks about other accounts or processes without admin too.
- `ItemTemplate` must not use a bare `ContentPresenter`: it nests itself until the app crashes.
- WPF `Toggle()` from UI Automation doesn't raise `Click`, so tests have to really click a switch.
- Undo and Uninstall don't cover the Startup apps switches, the Dark mode switch or removed built-in apps.
- The 1 GB browser limit is a Chrome and Edge policy. Opera has no such policy. Other programs' own windows can't be restyled, only their title bar colour.
- Installed at `C:\Users\T490\FabiosWindowsRemixer\FabiosWindowsRemixer.exe` and pinned to the taskbar.
- For about a minute after a release the app may still say "Up to date".
- A session in the Claude desktop app sees its own private copy of most of HKCU, and so does an app started from it. To reach the real settings, open the app with `explorer.exe <path>`.
