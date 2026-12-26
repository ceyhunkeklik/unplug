# Unplug

**Turn off the monitors you don't need, and get them back exactly as they were.**

Unplug switches off any monitor in Windows with one click or one shortcut, as if you had pulled its cable. When you
turn it back on, everything returns: position, resolution, refresh rate, scale, HDR, color calibration and your windows.

[![Build](https://github.com/ceyhunkeklik/unplug/actions/workflows/build.yml/badge.svg)](https://github.com/ceyhunkeklik/unplug/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/ceyhunkeklik/unplug?include_prereleases&sort=semver)](https://github.com/ceyhunkeklik/unplug/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4.svg)](#requirements)
[![Architectures](https://img.shields.io/badge/arch-x64%20%7C%20arm64-555.svg)](#download)

<p align="center">
  <img src="docs/images/monitors.png" width="32%" alt="The monitor map with two monitors on and one off, and a switch for each monitor" />
  <img src="docs/images/presets.png" width="32%" alt="Three presets named Gaming, Work and Laptop only, each with a small map and a shortcut" />
  <img src="docs/images/technical-info.png" width="32%" alt="Technical information about three monitors side by side" />
</p>

https://github.com/user-attachments/assets/4ef4f3aa-1e37-4f6e-9967-bffcf1ef310c

## Features

- **Click a monitor to turn it off.** The map shows your monitors the way they are arranged on your desk.
- **Presets:** save which monitors are on for gaming, work or the couch, and switch with one click.
- **Global shortcuts** for each monitor, each preset, the next preset and "turn on all monitors". You can change or
  remove every one of them.
- **A menu next to the clock** with every monitor and preset, so you rarely need the window.
- **Your windows come back too.** Windows that were on a monitor return to it when it is turned on again.
- **Remembers sleep:** monitors that were off stay off after the PC wakes up.
- **Technical information:** connection, signal, color, HDR and supported modes of all monitors side by side.
- **43 languages,** including Arabic and Hebrew with a mirrored layout. Changing the language applies at once.
- **Light and dark themes** that follow Windows.
- **Updates with your approval:** Unplug tells you when there is a new version. An installed copy can download, verify
  and start the installer for you; a portable copy links to the download.

| Default shortcut | What it does |
| --- | --- |
| `Ctrl+Alt+Shift+1` to `9` | Turns that monitor off or on |
| `Ctrl+Alt+Shift+0` | Turns on all monitors |
| `Ctrl+Alt+Shift+P` | Goes to the next preset |

<p align="center">
  <img src="docs/images/dark.png" width="60%" alt="Unplug in the dark theme" />
</p>

## Why Unplug

A black screen with no way back is the worst thing a tool like this can do. These rules are built in:

- **There is always one monitor on.** Unplug refuses to turn off the last one.
- **The layout is saved to disk before every change,** so it can be restored after a crash or a restart.
- **A separate guard process watches every change.** If Unplug crashes or hangs halfway, the guard turns the monitors
  back on.
- **Nothing is written to Windows' permanent display settings.**
- **Closing Unplug turns every monitor back on first.**
- **No telemetry.** The only network connection is an update check with GitHub when the window opens, which you can
  turn off ([privacy](PRIVACY.md)). No administrator rights to use it.

If you ever cannot see anything, press `Ctrl+Alt+Shift+0`, or `Win+P` to use Windows' own menu.

## A native Windows app

- **WinUI 3 and the Windows App SDK 2.7** draw the window, with Fluent design and Mica. There is no browser engine.
- **.NET 11 and C# 15.** The downloads are self-contained, so there is no runtime to install.
- **Two small programs.** `Unplug.exe` is the window, and it leaves memory when you close it. `Unplug.Tray.exe` is the
  icon next to the clock. It is plain Win32, sleeps when idle, and makes all the changes.
- **Native x64 and arm64 builds.**

## Download

Get the latest version from [Releases](https://github.com/ceyhunkeklik/unplug/releases):

| File | What it is |
| --- | --- |
| `Unplug-<version>-win-x64-setup.msi` | Installer for most PCs: installs to Program Files and adds a Start menu shortcut |
| `Unplug-<version>-win-arm64-setup.msi` | Installer for Arm PCs |
| `Unplug-<version>-win-x64-portable.zip` | Portable: extract anywhere and run `Unplug.exe` |
| `Unplug-<version>-win-arm64-portable.zip` | Portable for Arm PCs |

- **Unsigned builds:** the builds are not code-signed yet, so Windows SmartScreen may warn before the first start.
  Choose **More info**, then **Run anyway**.
- **Verify a download:** each release has a `SHA256SUMS.txt` (check it with `sha256sum -c SHA256SUMS.txt`, or
  `Get-FileHash <file>` in PowerShell), and every file has a build provenance attestation that proves it was built
  from this repository by GitHub Actions: `gh attestation verify <file> --repo ceyhunkeklik/unplug`.
- **Your data:** settings are kept in `%LocalAppData%\Unplug`. Uninstalling Unplug keeps them.

### Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- An x64 or arm64 PC

Unplug is developed and used on Windows 11 on an x64 laptop with two external monitors. Reports from Windows 10, Arm
PCs and other setups are welcome.

### Known limit

If you rearrange the other monitors in Windows' settings while one is off, turning that one on brings back the earlier
arrangement. Changes to resolution, refresh rate, scale and HDR are kept.

## Building from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
git clone https://github.com/ceyhunkeklik/unplug.git
cd unplug
dotnet build -c Release -p:Platform=x64
dotnet test -c Release -p:Platform=x64
```

[CONTRIBUTING.md](CONTRIBUTING.md) explains how to build the packages and how to try the window without touching your
monitors. [docs/versioning.md](docs/versioning.md) explains how versions and releases work: Unplug follows
[Semantic Versioning](https://semver.org).

## Roadmap

- Code-signed builds
- Microsoft Store and winget releases

## Contributing

Contributions are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) and the
[Code of Conduct](CODE_OF_CONDUCT.md). To report a security issue, see [SECURITY.md](SECURITY.md).

## License

Unplug is [MIT licensed](LICENSE). Third-party components are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The Unplug name and logo are not covered by the MIT License;
see [TRADEMARKS.md](TRADEMARKS.md).
