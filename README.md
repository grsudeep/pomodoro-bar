# Pomodoro Bar

A tiny, fast Pomodoro timer for Windows that lives **on your taskbar**.

A small bar sits in the empty part of your taskbar and shows the time left, the name of what you are working on, and the current phase, so you can glance at it any time and remember what you started.

| Main window | Taskbar mini-bar |
|---|---|
| ![Main window](docs/main-window.png) | ![Mini-bar](docs/mini-bar.png) |

## Install (1 minute)

1. Go to the [**Releases**](../../releases/latest) page and download **`PomodoroBar-Setup.exe`**.
2. Double-click it and press **Install**. That's it.

No administrator rights, nothing else to install. The app starts right away; to keep it on your taskbar, right-click its icon there and choose **Pin to taskbar**.

> **"Windows protected your PC"?** The file is not code-signed (that costs money), so SmartScreen shows this for any new app.
> Click **More info → Run anyway**. The full source code is in this repository if you want to check it, or build it yourself (see below).

Works on Windows 10 and 11. It needs .NET Framework 4.x, which is already part of Windows.

## Uninstall

Any of these:

- **In the app:** Options → **Uninstall…**
- **Windows Settings → Apps → Installed apps → Pomodoro Bar → Uninstall**

It removes the program, its shortcuts, "Start with Windows" and your saved settings.

## Features

- **One-click timers**: 10, 30 and 60 minute tiles, or **Custom** for any length (arrows move in 5-minute steps).
- **Name your session** (optional; Enter starts without one). The name shows on the mini-bar.
- **Mini-bar on the taskbar**, sized to its content. Click to pause/resume, right-click for a menu. Place it on the **left, center or right**. It adapts to a taskbar at the bottom, top, left or right, to small icons and to auto-hide.
- **Soft chime until you stop it**: repeats until you click the mini-bar or press *Stop alarm*.
- **Pomodoro cycle**: focus sessions, short breaks and a long break; change "sessions before long break" any time.
- **Safe**: starting a new timer while one is running asks before replacing it.
- **Survives a restart**: a running or paused timer picks up where it left off.
- Taskbar progress bar, flashing icon and a notification when time is up. Follows your light/dark theme.
- **Very light**: about 0 % CPU and ~5 MB of memory. No internet access, no tracking.

## How to use

- **Start:** click a tile (10 / 30 / 60 min), optionally type a name, press **Enter**.
- **Mini-bar:** left-click = pause/resume · right-click = menu · middle-click = open the window.
- **When time is up:** click the mini-bar (or *Stop alarm*) to silence the chime.
- **Closing the window** keeps the timer running. To quit, right-click the mini-bar or tray icon → **Exit**.
- **Options:** edit timer tiles, choose the mini-bar position, start with Windows, auto-start the next phase. A built-in **How to use** page is in there too.

Settings live in `%APPDATA%\PomodoroBar\settings.txt`.

## Build from source

Only Windows is needed. The C# compiler is part of it (no Visual Studio, no SDK):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This creates `dist\PomodoroBar-Setup.exe` (the app packed into a one-file installer).

```
src/      Program.cs (the app) · Install.cs (install/uninstall helpers) · Setup.cs (the installer) · app.manifest
assets/   app.ico
docs/     screenshots
build.ps1
```

Developer switches for `PomodoroBar.exe`: `--fast` (a "minute" lasts one second), `--minimized`, `--fake-taskbar=top|left|right|bottom`.

## License

MIT, see [LICENSE](LICENSE).
