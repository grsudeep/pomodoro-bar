<div align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/logo-dark.png">
    <img alt="Pomodoro Bar" src="docs/logo-light.png" height="130">
  </picture>
</div>

<br>

<div align="center">
  <a href="https://github.com/grsudeep/pomodoro-bar/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/grsudeep/pomodoro-bar?style=for-the-badge&color=e5503e&label=version"></a>
  &nbsp;
  <a href="https://github.com/grsudeep/pomodoro-bar/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/grsudeep/pomodoro-bar/total?style=for-the-badge&color=2ea043&label=downloads"></a>
  &nbsp;
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=for-the-badge&logo=windows11&logoColor=white">
  &nbsp;
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-lightgrey?style=for-the-badge"></a>
</div>

<br>

**Pomodoro Bar** is a tiny, fast Pomodoro timer that sits **on your Windows taskbar**. A small bar shows the time left and the name of what you are working on, so you can glance at it and remember what you started. About 0 % CPU and ~5 MB of memory.

**Supports:** Windows 10 and Windows 11.

<br>

<div align="center">
  <a href="https://github.com/grsudeep/pomodoro-bar/releases/latest">
    <img alt="Pomodoro Bar: main window and taskbar mini-bar" src="docs/hero.png" width="100%">
  </a>
</div>

<br>

## Download

<div align="center">
  <a href="https://github.com/grsudeep/pomodoro-bar/releases/latest/download/PomodoroBar-Setup.exe"><img alt="Download for Windows" src="docs/btn-download.svg" width="300"></a>
  &nbsp;&nbsp;&nbsp;
  <a href="#how-to-use"><img alt="How to use" src="docs/btn-howto.svg" width="220"></a>
</div>

<br>

1. Click **Download for Windows** (or get `PomodoroBar-Setup.exe` from the [Releases](https://github.com/grsudeep/pomodoro-bar/releases/latest) page).
2. Open the file and press **Install**. No administrator rights needed, nothing else to install.
3. To keep it on your taskbar, right-click its icon there and choose **Pin to taskbar**.

> **"Windows protected your PC"?** The file is not code-signed (that costs money), so SmartScreen shows this for any new app.
> Click **More info → Run anyway**. The full source code is in this repository if you want to check it, or build it yourself (see below).

## Features

- **One-click timers**: 10, 30 and 60 minute tiles, or **Custom** for any length (arrows move in 5-minute steps).
- **Name your session** (optional; Enter starts without one). The name shows on the mini-bar.
- **Mini-bar on the taskbar**, sized to its content. Click to pause/resume, right-click for a menu. Place it on the **left, center or right**. It adapts to a taskbar at the bottom, top, left or right, to small icons and to auto-hide.
- **Soft chime until you stop it**: repeats until you click the mini-bar or press *Stop alarm*.
- **Pomodoro cycle**: focus sessions, short breaks and a long break; change "sessions before long break" any time.
- **Safe**: starting a new timer while one is running asks before replacing it.
- **Survives a restart**: a running or paused timer picks up where it left off.
- Taskbar progress bar, flashing icon and a notification when time is up. Follows your light/dark theme.
- **Private**: no internet access, no tracking.

## How to use

- **Start:** click a tile (10 / 30 / 60 min), optionally type a name, press **Enter**.
- **Mini-bar:** left-click = pause/resume · right-click = menu · middle-click = open the window.
- **When time is up:** click the mini-bar (or *Stop alarm*) to silence the chime.
- **Closing the window** keeps the timer running. To quit, right-click the mini-bar or tray icon → **Exit**.
- **Options:** edit timer tiles, choose the mini-bar position, start with Windows, auto-start the next phase. A built-in **How to use** page is in there too.

Settings live in `%APPDATA%\PomodoroBar\settings.txt`.

## Uninstall

Any of these:

- **In the app:** Options → **Uninstall…**
- **Windows Settings → Apps → Installed apps → Pomodoro Bar → Uninstall**

It removes the program, its shortcuts, "Start with Windows" and your saved settings.

## Build from source

Only Windows is needed. The C# compiler is part of it (no Visual Studio, no SDK):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This creates `dist\PomodoroBar-Setup.exe` (the app packed into a one-file installer).

```
src/      Program.cs (the app) · Install.cs (install/uninstall helpers) · Setup.cs (the installer) · app.manifest
assets/   app.ico
docs/     images used by this page
build.ps1
```

Developer switches for `PomodoroBar.exe`: `--fast` (a "minute" lasts one second), `--minimized`, `--fake-taskbar=top|left|right|bottom`.

## License

MIT, see [LICENSE](LICENSE).
