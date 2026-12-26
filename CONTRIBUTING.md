# Contributing to Unplug

Thanks for your interest in improving Unplug! This document explains how to build the project and how changes get
merged.

## Prerequisites

- Windows 10 version 2004 (build 19041) or later, x64 or arm64
- [.NET 11 SDK](https://dotnet.microsoft.com/download) (the version is set in `global.json`)
- Optional: Visual Studio 2026 with the *WinUI application development* workload

## Build and test

```powershell
dotnet build -c Release -p:Platform=x64
dotnet test -c Release -p:Platform=x64
```

The tests run against a simulated Windows and never touch your monitors.

To try the window without touching your monitors, build it with simulated display changes:

```powershell
dotnet publish src/Unplug.App -c Release -p:Platform=x64 -p:UiTest=true -o publish/ui-test
```

To make the portable zip and the installer in `dist`:

```powershell
./installer/New-Package.ps1 -Platform x64
```

The project stays on WiX 5, because later WiX versions ask projects that earn money to accept a maintenance fee
agreement.

## How it is put together

| Folder | What it is |
| --- | --- |
| `src/Unplug.Core` | Display engine, presets, settings, languages. No user interface. |
| `src/Unplug.Tray` | The background program: icon, menu, shortcuts. It makes every display change, one at a time. |
| `src/Unplug.App` | The window. It shows the state the background program sends and sends commands back over a named pipe that only the current user can open. |
| `tests/Unplug.Core.Tests` | Tests with a simulated Windows |
| `installer` | Windows Installer package and packaging scripts |

## Safety rules

A mistake here can leave someone with no picture, so the engine is held to strict rules:

- One monitor always stays on.
- The layout is on disk before a change starts, and the guard process is running.
- Changes are not saved to Windows' permanent display settings.
- New engine logic has tests that use the simulated Windows.

## Languages

All text is in `src/Unplug.Core/Languages`, one JSON file per language. To add one, copy `en-US.json`, translate it and
raise the number of languages in `LocTests.cs`. The tests find missing texts and placeholders. Most translations were
written without a native speaker's review, so corrections are welcome.

## Workflow

1. Create a branch from `main`, such as `feat/preset-order` or `fix/menu-position`.
2. Commit your changes with [Conventional Commits](https://www.conventionalcommits.org/) messages in English, such as
   `fix(tray): keep the menu on the screen`. Scopes: `app`, `tray`, `core`, `installer`, `tests`, `ci`, `docs`, `repo`.
3. Open a pull request against `main` and fill in the template.
4. CI must pass. A maintainer reviews the change and squash merges it.

Follow `.editorconfig`; the build treats warnings as errors. Use theme resources instead of fixed colors, and give
controls without visible text an accessible name.

## Releases

The version is set only in `Directory.Build.props`. A maintainer releases by pushing a matching tag; see
[docs/versioning.md](docs/versioning.md).

## Original work

Contributions must be your own work and are licensed under the [MIT License](LICENSE).
