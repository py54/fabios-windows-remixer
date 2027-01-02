# Fabio's Windows Remixer: context for new sessions

One small Windows 11 app (C# 5, WPF, .NET Framework 4.8, no packages) that speeds up Windows and replaces parts of its look. Made for Fabio's Lenovo T490, used for gaming.

## Ship an update
1. Edit the code, run `bump.ps1` (raises the version in `Core.cs` by one), push to `main`.
2. GitHub Actions (`build.yml`) builds it on Windows, runs it, and publishes a release with `FabiosWindowsRemixer.exe` and `version.txt` (version and SHA-256).
3. The installed app checks `version.txt` and asks "Do you want to update right now?" at the top right. Yes: it swaps its own file in place and restarts. Not now: a small button stays there.

Versions (Fabio's rule since 1.0.13): every update is one higher. After 1.0.99 comes 1.1.0, after 1.99.99 comes 2.0.0. The 12 older versions were renumbered: 1.1.0=1.0.1, 1.1.1=1.0.2, 1.1.2=1.0.3, 1.1.3=1.0.4, 1.2.0=1.0.5, 1.2.1=1.0.6, 1.2.2=1.0.7, 1.3.0=1.0.8, 1.3.1=1.0.9, 1.4.0=1.0.10, 1.5.0=1.0.11, 1.6.0=1.0.12 (their exe files still show the old number, and so do notes below).
Apps with an old number read `latest.txt`, which always points to release `v1.6.1`, the bridge to the new numbers. Never delete it. The repository must stay public, or the app can't update.

No version bump means no release. Screenshots from the last run on real Windows are on the `ci-shots` branch.

## Files
- `Core.cs`: tweaks (each saves the old value first, so Undo restores it), startup apps, closing apps, Windows calls.
- `Main.cs`: entry point, colours and control styles (`Ui`), the main window.
- `Bars.cs`: `--bars` process with the Dock and top bar.
- `Shell.cs`: style options (`Opt`), Start menu, quick settings, calendar, Windows key hook.
- `Icons.cs`: the one icon set (`Glyph`, 24 px grid, same rounded line) and the animated Windows logo (`WinLogo`).
- `test.ps1` with `test-speed.ps1` `test-full.ps1` and `test-files.ps1`: the tests. GitHub runs them in parts side by side (`PART`: app, keys, update, files, settings, tasks, desk, dock, menu, start; see `build.yml`).
- `Settings.cs`: our own Settings app (`--settings=wifi`, `about` and so on; keys in `SettingsWindow.Keys`) and `Kit`, the rows and buttons every window shares. `Connect.cs`: Wi-Fi, Bluetooth and the Wi-Fi pop-up. `test-settings.ps1` tests both.
- `Desk.cs`: Tidy desktop, the fixed grid for the icons of the real Windows desktop.
- `Files.cs`: `--files` window, plus the shared window frame.
- `Update.cs`: the updater.

## What Fabio wants
- Everything off until he turns it on. Switches act at once and can be undone.
- Calm, Apple-like look: sidebar with plain line icons in the text colour, soft glass cards on the purple and blue glow (Fabio likes the glow), no coloured icon tiles (Fabio finds those AI-looking), segmented controls, system-blue default. Simple and not confusing.
- Window buttons are our own icons: a dash, two squares and an X on the right. No Mac traffic lights.
- Memory (private working set, like Task Manager), measured on GitHub: a window about 20 MB in use and 2 MB ten seconds after you leave it, the Dock about 4 MB at rest. `Ui.Rest`, `Ui.Busy` and `Ui.Idle` do that. Start still opens in about 80 ms after a rest, because it is made ahead of time. WPF can't run an open window in 10 MB.
- Custom replacements in place of Windows ones. The Windows taskbar must stay hidden at the bottom edge while the Dock is on.
- Must stay pinnable to the taskbar: keep the same file path and don't set an app ID.
- Uninstall must put the whole PC back to normal. Never leave the taskbar hidden, even after a crash.
- Light on memory and processes. Free tools only.

## Rules
- Never send fake key presses or run long UI scripts on Fabio's PC without asking first. One was cut off halfway on 31 Dec 2026: the Windows key stayed down and the taskbar stayed invisible.
- C# 5 only (built with the compiler that ships with Windows).
- Never weaken Defender, Windows Update or Memory Integrity.
- Anything new that changes Windows goes in as a `Tweak` so Undo covers it.

## Where things stand (31 Dec 2026, version 1.0.15)
- Start opens in about 65 ms on GitHub's machine (1.1.3 took about 350 to 420 ms). No fade or slide on pop-ups: measured, each frame is costly without the graphics chip.
- Files: path you can click or type, This PC with free space, sorting, picture view, search inside folders, drag and drop, undo for rename and move, new text file, ZIP, Open with, Properties, Terminal, Quick access pins, live refresh, and the full Windows menu under "More options". It has no tabs and no preview pane. Undo doesn't cover delete (use the Recycle Bin) or copy.
- Speed page starts with "Free up memory": other accounts still signed in, open apps, startup apps, restart.
- The Dock checks for updates 2 minutes after it starts and every 30 minutes, and asks before it installs one. Not during full-screen games. While the main window is open, that window checks every 5 minutes instead.
- Full screen: a Windows event tells the Dock at once that another window is in front, so it leaves and returns in under 50 ms. A maximised window with a title bar is not full screen. An update waits until no window fills the screen.
- Tried and dropped, measured on GitHub: drawing with the graphics chip (slower there, never tried on a real one), reusing file rows, rougher Dock icons while moving.
- The app never touches Roblox (no reading, changing or closing of the game by itself), so there is nothing to get banned for. Keep it that way.

- Dock pins: `HKCU\Software\FabiosWindowsRemixer\Dock`, 1 = kept, 0 = pinned in Windows but taken out of the Dock. The Windows pin itself is never touched. Store apps are kept as `shell:AppsFolder\<id>`.
- Tidy desktop (1.4.0) lays out Windows' own desktop icons (8 x 4, 12 x 6 or 16 x 8), it is not a window of ours: nothing breaks and it costs no memory. Cells are kept per size in `HKCU\Software\FabiosWindowsRemixer\Desktop\<columns>`. The Dock puts them back after a screen change and reads them when you leave the desktop.
- Task Manager is page 2 of the main window. It reads everything with one call (`Native.Processes`). Ctrl+Shift+Esc opens it, except during full-screen games, where Windows' own opens.
- Pages for `--page=`: 0 Speed, 1 Startup apps, 2 Task Manager, 3 Settings (opens the Settings window), 4 Customize, 5 Undo, 6 Debloat.
- Desktop menu (1.5.0): a mouse hook that only exists while the pointer is over the desktop. Shift, or "More options", gives the one from Windows. "Remove from desktop" moves files to `FabiosWindowsRemixer\Off the desktop` in the user folder and hides the Recycle Bin and the like the way Windows does; Customize lists them with "Put back". Undo everything and Uninstall put them back too.
- Start with Windows: the Run key has `--bars --boot`; `--boot` shows the loading screen (`Boot` in `Bars.cs`, at most 12 seconds). Windows' own wait for startup apps (`Explorer\Serialize`) is set to 0 and restored when it is turned off.
- Nothing stays under the top bar: `KeepBelow` moves such a window down. Not maximised or full-screen windows, and never Roblox.
- Storage cleaner (1.6.0): `Cleaner` in `Settings.cs`, on the Storage page. A fixed list of places, never the user's own files. A folder is renamed first, so one that is in use stays whole. Temporary files only after two days.
- Cursor (1.6.0): style, size, shadow, trail and so on are on Mouse and keyboard. A colour of your own is made by Windows' Settings; its files then show up as "Your colour".
- Memory bar (1.6.0): "Windows core and drivers" is the kernel pools, "Shared by apps, and graphics" is what is left over (not measured piece by piece). "Free up" (`Core.FreeUp`) empties the working sets of this account's background apps, never the app in front and never Roblox. Windows can't idle in 50 MB, or both parts under 1 GB: told Fabio on 31 Dec 2026.
- Restart pop-up: a `Tweak` with `Restart=true` asks after it is turned on or off.
- Core and driver memory (pools) can't be squeezed by an app, measured on GitHub; only a fresh start clears it. "Lowest Windows memory" therefore turns fast startup off. "Empty Windows' file cache" works (305 to 0 MB) but fills again.
- Dock order: `DockOrder` in the app's key.
- Settings changes what Windows lets a normal user change; the rest is under "Only in Windows itself". These are the user's own choices, so Undo doesn't cover them.
- Never tried for real: joining a new Wi-Fi network, adding a Bluetooth device, uninstalling from the Apps page. GitHub's machine has no Wi-Fi or Bluetooth.

- The Dock slides away when a window lies over it, and then its icons are 200 below the screen. The tests first move GitHub's own window out of its way (`test.ps1`), or clicks miss at random.
- Dock icons reach down to the last pixel of the screen, so clicks at the edge hit them.

Always test on GitHub, never on Fabio's PC. Pictures and `result.txt` are on the `ci-shots-<part>` branches. To test without releasing, push a branch and start the workflow by hand; only `main` releases.

Good to know:
- GitHub's machine always runs as admin, Fabio's PC doesn't. Check anything that asks about other accounts or processes without admin too.
- `ItemTemplate` must not use a bare `ContentPresenter`: it nests itself until the app crashes.
- WPF `Toggle()` from UI Automation doesn't raise `Click`, so tests have to really click a switch.
- Undo and Uninstall don't cover the Startup apps switches, the Dark mode switch or removed built-in apps.
- The 1 GB browser limit is a Chrome and Edge policy. Opera has no such policy. Other programs' own windows can't be restyled, only their title bar colour.
- Installed at `C:\Users\T490\FabiosWindowsRemixer\FabiosWindowsRemixer.exe` and pinned to the taskbar.
- For about a minute after a release the app may still say "Up to date".
- A session in the Claude desktop app sees its own private copy of most of HKCU, and so does an app started from it. To reach the real settings, open the app with `explorer.exe <path>`.
- Hidden icons (1.0.14): `Tray` in `Shell.cs`. The Windows taskbar is shown for a moment, still see-through, and not set to slide away, because Windows empties it otherwise (measured); then its own list of hidden icons opens. `Tray.Busy` keeps the Dock from hiding it too early.
- Dock like the Windows taskbar (1.0.14): a click on the app in front puts it down, middle click opens another, the menu lists the open windows, files dropped on an app open in it, files dropped on the Recycle Bin go there. Win+1 to Win+9 follow our Dock, Win+N opens our calendar.
- Start search (1.0.14): sums (`StartMenu.Sum`), tools and paths you type, file search in Files (`--files <folder> <words>`), web search.
- Still Windows' own, on purpose: Night light, hotspot, cast, second screen, clipboard history, Run, Task View and snapping. We only open them.
- Updating screen (1.0.14): `Boot` in `Bars.cs`, full screen with bar and percent. The old version fills 0 to 90% (download, check; Cancel works until then, the files are swapped at 90%), starts the new one with `--updated` and stays until the new one's screen shows; that one fills the rest while it starts and waits for Okay. Versions before 1.0.14 don't have the first half.
- Questions: always `Bars.Confirm` or `Kit.Ask` (first line = title, red button for what can't be undone), never MessageBox. MessageBox is only for unexpected errors.
- `Extra.cs` (1.0.15): settings that used to open Windows' own Settings (`More` reads and changes them, the rest of `SettingsWindow` shows them). Fabio wants everything in our own window; Windows' Settings may only be reached through `Kit.Backup`, a folded row at the bottom of a page.
- Every custom part needs an off switch, under Customize, "Use the custom or the Windows one" (Fabio).
- Setup (1.0.17): the same exe with "Setup" in its file name (`SetupWindow` in `Setup.cs`, `Core.Target` is the app it installs). Steps: what it does, terms and privacy, install; then the Boot screen as "downloading". Always gets the newest release. Goes to `%LOCALAPPDATA%\Programs\FabiosWindowsRemixer`, or over the one that is already listed in Windows. Opened without Setup by someone new (no app key yet), the app shows the first two steps.
- `TERMS.md` and `PRIVACY.md` are built into the app and shown in Setup and on About. Change the date in them AND in `SetupWindow.Agree` together. If the app ever sends anything new over the internet, `PRIVACY.md` must say so first.
- Keep idle apps small (1.0.17): `Boost.Shrink`, every 30 seconds from the Dock, off at first. Never the app in front, never a game, never an app that used more than 1% of a core. Since 1.0.18 it looks at all memory of an app, shared too.
- Memory on Fabio's PC, measured 1 Jan 2027 at the desktop: core and drivers about 0.6 GB (pools 523 MB, driver code 59 MB, no tag above 48 MB, so no leak), graphics chip 0.2 to 0.4 GB, apps 2.4 GB of their own, the rest shared pages of apps. 10.5 of 16 GB was available.
- Game boost (1.0.18): `Boost.cs`, a tweak (`boost`), needs the Dock. A game is a full-screen window, or an app in Windows' own list (`GameConfigStore\Children`), browsers left out. Background apps go to efficiency mode (not ones with sound), idle ones shrink every 10 seconds, power mode goes to Best performance. Ends with the game; `Boost.PowerBack` also runs in the guard after a crash. The game process itself is never opened. Since 1.0.22 Roblox Studio behind a game counts as a background app.
- Public wording (Fabio): never name one game in the app, say "games".
- Fabio's PC, 1 Jan 2027: one 16 GB memory stick (single channel, slows the graphics chip), and the power mode was "Long battery life" while plugged in. Both cost FPS.
- Left out on purpose, no real effect: network throttling and Nagle tweaks, processor priority registry tweaks, emptying the standby list all the time.
- Screen scale (1.0.19): `app.manifest` makes every window follow its own screen (PerMonitorV2). Sizes come from `Ui.ScreenW/ScreenH/WorkW/WorkH/Scale`, never from WPF's `SystemParameters`: those keep the scale of the sign-in. Open bars kept their old size, so `Bars.Fit` makes them again. The manifest must keep `asInvoker`, or Setup asks for an administrator. Test part `scale` changes the scale for real on GitHub.
- Full screen (1.0.19): `Bars.Follow` listens to the front window's size, so the bars react at once. Alt+Tab, Start and Search never count as full screen (`passing`). The bar fades, the Dock slides.
- Folders open in our Files (1.0.20): `Core.OpenFolders` makes `open` of Directory, Drive, This PC and the user folder ours, in HKCU Classes only. On whenever the Dock starts with Files set to Custom; off with Files set to Windows, glass desktop off, Undo and Uninstall. It leaves another file manager alone. Not covered: programs that ask Explorer itself ("Show in folder" in a browser), ZIP files, the Recycle Bin.
- Energy saver (1.0.20): Windows 11's Energy saver can be on while plugged in and overrules the power mode. Measured on Fabio's T490: 6 W and 0.9 GHz with it, 15 W and 2.0 GHz without (4 cores busy). `More.Saving` reads it and switches it through the same part as Windows' Settings (`SettingsHandlers_OneCore_BatterySaver.dll`, `GetSetting`, not an official way). `More.HoldSpeed` keeps it off while Best performance is chosen and the PC is plugged in. Writing the registry value does nothing until a restart.
- The Dock must unhook every `SetWinEventHook` before it closes (`hooks` in `Bars.cs`): 1.0.19 crashed in 5 of 6 tries when it closed while a window moved.
