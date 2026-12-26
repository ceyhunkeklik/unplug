# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **Microsoft Store package** (MSIX) for x64 and arm64. The Store updates that copy, so it has no update check, and
  **Start with Windows** uses a Windows startup task. Everything else is the same.

## [1.0.0] - 2026-12-26

The first public release.

### Added

- **Monitor map:** click a monitor to turn it off or on. Its position, resolution, refresh rate, scale, HDR and color
  calibration come back with it.
- **Presets:** save which monitors are on and switch with one click.
- **Global shortcuts** for each monitor, each preset, the next preset and turning on all monitors.
- **Menu next to the clock** with every monitor and preset.
- **Windows return** to the monitor they were on when it is turned on again. You can turn this off.
- **After sleep,** monitors that were off stay off. You can turn this off.
- **Technical information** about every monitor side by side, with a button that copies it.
- **Safety:** the last monitor cannot be turned off, the layout is saved before every change, and a separate guard
  process turns the monitors back on if a change does not finish. Closing Unplug turns every monitor on first.
- **43 languages,** with a mirrored layout for Arabic and Hebrew, and light and dark themes that follow Windows.
- **Downloads:** self-contained portable zips and Windows Installer packages for x64 and arm64.
- **Update check** (Settings, on by default): when the window opens, Unplug asks GitHub whether a newer version exists
  and, if so, shows a bar at the top. An installed copy downloads the new installer, checks it against the SHA-256 hash
  GitHub lists, and starts it; Windows asks for approval. A portable copy links to the release page. Nothing is
  downloaded until you choose to. **Check now** in Settings checks on demand. Pre-releases are not offered.
- **Privacy:** no telemetry. The only network connection is the optional update check, which you can turn off.

[Unreleased]: https://github.com/ceyhunkeklik/unplug/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/ceyhunkeklik/unplug/releases/tag/v1.0.0
