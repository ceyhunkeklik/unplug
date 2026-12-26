# Privacy policy

_Last updated: 2026-12-26_

Unplug does not collect, send or share any data. It makes no network connections: no telemetry, no analytics, no
crash reports, no update check. It has no accounts and shows no ads. The links in Settings open in your
browser, and only when you click them.

## What Unplug keeps on your PC

Unplug reads information about your monitors from Windows. It writes only these files, all under
`%LocalAppData%\Unplug`:

| File | Contents |
| --- | --- |
| `config.json` | Your settings, presets, shortcuts, monitor names, and the Windows device path of each monitor |
| `layout.json` | The last known display layout, so that monitors can come back as they were |
| `errors.log` | Unexpected errors, if there were any. Paths in it can include your Windows user name. |

If you turn on **Start with Windows**, Unplug adds one entry under
`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`. Turning it off removes the entry.

Removing the `%LocalAppData%\Unplug` folder removes everything Unplug has stored.

## Before you share technical information

The **Technical info** page can show monitor serial numbers and device paths. They stay on your PC unless you copy and
share them yourself.

## Changes and contact

Changes to this policy are recorded in this file's history. Questions can be asked by opening an issue at
<https://github.com/ceyhunkeklik/unplug/issues>.
