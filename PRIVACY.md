# Privacy policy

_Last updated: 2026-12-26_

Unplug does not collect any data about you. It sends no telemetry, analytics or crash reports, has no accounts and
shows no ads. The links in Settings open in your browser, and only when you click them.

## Update check

The only network connection Unplug makes on its own is the update check. When its window opens, Unplug asks GitHub's
public API (`api.github.com/repos/ceyhunkeklik/unplug/releases/latest`) whether a newer version exists. Like any web
request, this tells GitHub your IP address and that Unplug, with its version number, is asking. Nothing else is sent.
GitHub's own [privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement)
applies to that request.

If a newer version exists, Unplug says so. It downloads the installer from GitHub only when you choose **Download and
install**, checks that the file matches the SHA-256 hash GitHub lists for it, and starts it. You can turn the check off
in Settings, under **Check for updates**. **Check now** still checks once when you ask.

The Microsoft Store edition has no update check. The Microsoft Store updates it, so that edition makes no network
connection of its own.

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
The Microsoft Store edition uses a startup task instead, which Windows lists under **Settings > Apps > Startup**.

Removing the `%LocalAppData%\Unplug` folder removes everything Unplug has stored. Windows can keep the files of the
Microsoft Store edition in that app's own private folder instead, and removes that folder when you uninstall it.

## Before you share technical information

The **Technical info** page can show monitor serial numbers and device paths. They stay on your PC unless you copy and
share them yourself.

## Changes and contact

Changes to this policy are recorded in this file's history. Questions can be asked by opening an issue at
<https://github.com/ceyhunkeklik/unplug/issues>.
