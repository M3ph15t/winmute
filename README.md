# WinMute / AutoMute

**English** · [Deutsch](README.de.md)

**On Linux?** There is a separate version for PipeWire and KDE Plasma: [AutoMute for Linux](linux/README.md).

Mutes speakers and microphones on Windows according to rules you define – when you lock the PC, on sleep,
when Bluetooth headphones disconnect and Windows falls back to the speakers, and in any other case you can
put together from triggers, conditions, and actions. With a Windows 11-style interface (Mica, light/dark
following the system) in English and German.

Made for laptops that wake up in a backpack, keep playing out loud when you open the lid, or suddenly blare
through the speakers because the headphone battery ran out.

![Rules](docs/rules.png)

## Quick start

1. Install the **.NET 8 Desktop Runtime** if you don't have it
   ([download](https://dotnet.microsoft.com/download/dotnet/8.0), “.NET Desktop Runtime” x64).
2. Download `AutoMute.exe` from the [releases](https://github.com/M3ph15t/winmute/releases/latest) and put it
   in a folder together with this repository (needed for `einrichten.ps1`, the setup script).
3. Set it up:
   ```powershell
   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Exe .\AutoMute.exe
   ```
4. Start menu → **AutoMute** opens the settings. Test: lock the PC (Win+L), then check the “Log” page.

To build it yourself, you need the .NET 8 SDK; leave out `-Exe` and `einrichten.ps1` builds first.

### Language

AutoMute follows the Windows display language: German on a German Windows, English everywhere else. To change
it, go to **Service and info → Sprache / Language**. `AutoMute.exe --sprache en` (or `--language en`) sets the
language for a single start; `einrichten.ps1 -Sprache en` does the same for the messages of the setup script.

File names, command-line switches, and the names of the scheduled tasks are German in every language, because
existing installations rely on them. They are explained below.

## What it does

A rule applies when **one** of its triggers occurs and **all** conditions are met. Its actions then run in
order – optionally after a delay, after which the conditions are checked again.

| | |
|---|---|
| **Triggers** | PC locked / unlocked · sleep or hibernation · wake · default audio device changes (playback, microphone, or both) · audio device disconnected / connected · power unplugged / plugged in · service starts · external call (`AutoMute.exe <text>`) |
| **Conditions** | default device is named / not named … · previous default was named … · affected device is named … · device connected / not connected · time from–to (also across midnight) · on battery / plugged in · app running / not running · PC locked / unlocked |
| **Actions** | mute · unmute · set volume in % · wait |
| **Targets** | all devices · all playback devices · all microphones · default playback device · default microphone · the affected device · device by name |

Device names: part of the name is enough, case doesn't matter, separate several with `|`
(`Headphones|Headset`). Apps without `.exe` (`ms-teams|Zoom`).

![Rule editor](docs/rule-editor.png)

### Default rules

1. **Lock and sleep** – PC locked, sleep/hibernation, or a call from Task Scheduler
   → mute all speakers and microphones.
2. **Audio device changes** – the default playback device or microphone changes → mute everything.

The rules are created in the language that is active at that moment; you can rename them at any time.

Rule 2 applies to *every* change, including when headphones connect. The **Headphones** page (see below) makes
sure they still have sound. Alternatively, add the condition “Default device is named… Playback” with part of
the name of your built-in speakers, and the rule only applies when Windows falls back to them (the **Devices**
page lists all names, with a copy button).

### Headphones

On the **Headphones** page you select external output devices – such as Bluetooth or wireless headphones – that
keep their last state. The principle: a selected device has sound after connecting, unless you last muted it
yourself. All other devices, such as the built-in speakers, are still muted by the rules.

To do this, AutoMute stores your last choice for each pair of headphones (`kopfhoerer-status.json`) and which
devices **it** has muted (`automute-stumm.txt`). AutoMute switches with its own identifier, which Windows reports
with every change; if anyone else switches (volume mixer, headset button, Devices page), it counts as your
setting. The Realtek audio service is the exception (see below).

| Event | Selected devices |
|---|---|
| are connected | saved state is restored; sound on if you never chose one (not while the PC is locked) |
| the Realtek audio service switches them | reverted: 3 times immediately, then at growing intervals |
| are disconnected | no change |
| a rule mutes “all devices”, “all playback devices”, or the default playback device | stay on; the log names them (“selected headphones, stays on: …”) |
| lock, sleep, call from Task Scheduler | are muted as well |
| unlock, sign-in | sound comes back for whatever AutoMute muted, as long as “Sound back on after unlocking” is on (default) |
| rule with “Device named…” or “Affected device” | applies to them too – explicit is explicit |

The Realtek audio service (`RtkAudUService64.exe`) copies the mute state of the built-in speakers to other
playback devices – typically 0 to 0.4 s after they connect. AutoMute recognizes it by its identifier and never
treats it as you. It also checks again 2.5, 6, and 12 s after connecting.

The page shows Bluetooth and USB devices, headphones and headsets (form factor as reported by the driver),
connected devices, and devices already selected; “Show all playback devices” shows the rest. A switch takes
effect immediately: selecting only lifts a mute set by AutoMute, deselecting mutes a connected device.

Windows lists some devices more than once – Bluetooth headphones also as “… Hands-Free” (telephony profile),
wireless headsets with separate channels for game and chat. Only what you select is kept on, so usually pick the
stereo entry, not “Hands-Free”. The number Windows adds when a device is paired again (“2- …”, “3- …”) doesn't
matter. The device name is stored in `regeln.json` (`Freigaben`, `FreigabeNachEntsperren`).

Apart from selected headphones, AutoMute only unmutes a device when a rule explicitly says so – with the default
rules, never.

## How it is built

AutoMute is one program with two roles:

| Call | Effect |
|---|---|
| `AutoMute.exe` | open settings (rules, devices, headphones, log, service) – only one window at a time |
| `AutoMute.exe --watch` | background service, applies the rules |
| `AutoMute.exe Aufgabe` | trigger “External call” with the text `Aufgabe` (German for “task”) |
| `AutoMute.exe --beenden` | stop the background service cleanly |
| `AutoMute.exe --geraete` | list audio devices in the console |
| `AutoMute.exe --einstellungen <page>` | open the settings on `Regeln` (rules), `Geraete` (devices), `GeraeteAlle` (all devices), `Kopfhoerer` (headphones), `Protokoll` (log), or `Info` |
| `AutoMute.exe --beispiel [page]` | show the interface with made-up devices: switches nothing, does not touch the service or your rules |
| `… --sprache auto\|de\|en` | in addition to any call: display language for this start |

`einrichten.ps1` creates two scheduled tasks under `\AutoMute\`:

1. **Watcher** – starts `AutoMute.exe --watch` at sign-in.
2. **Ereignis ist die Absicherung** (“the event is the safety net”) – starts `AutoMute.exe Aufgabe` on lock and on
   the events Kernel-Power 42 (sleep/hibernation) and 506 (Modern Standby). With Modern Standby, the sleep signal
   does not reliably reach normal programs; this task covers that. That is why the log often has two or three
   entries per event – this is intended.

Data in `%LOCALAPPDATA%\AutoMute\`: `regeln.json` (rules and settings; the service picks up changes immediately,
a damaged file leaves the previous rules active), `automute.log` (moved to `automute.log.alt` at 200 KB),
`kopfhoerer-status.json` (last choice per headphones: `true` = muted), and `automute-stumm.txt` (devices muted by
AutoMute itself, one device ID per line).

Memory: about 50 MB for the background service, about 190 MB for the settings window while it is open.

### Source code

Identifiers and comments are in German.

| Folder/file | Contents |
|---|---|
| `Kern/Audio.cs` | Windows Core Audio via COM (MMDevice, IAudioEndpointVolume, IMMNotificationClient, form factor and connection from the property store) – no third-party library |
| `Kern/Regeln.cs` | rule model, texts, JSON (System.Text.Json), paths, log |
| `Kern/Regelwerk.cs` | rule evaluation and headphone handling; testable without real devices through `IAudioZugriff`/`ISystemZustand` |
| `Kern/Waechter.cs` | background service: device notifications, lock/sleep (SystemEvents), power, file watching |
| `Kern/Sprachen.cs`, `Kern/Englisch.cs` | language selection and the English texts (German texts are in the source code) |
| `Gui/` | WPF with [WPF-UI](https://github.com/lepoco/wpfui) 4.3 (MIT) |
| `Program.cs` | command line |

C#, .NET 8 (`net8.0-windows`), x64. Core Audio notifications go through a queue on their own thread; lock and
sleep are handled directly in the event so that muting is finished before the PC sleeps.

**Pitfall:** WPF-UI's `NavigationView` wraps every page in its own scroll viewer. Combined with the page's scroll
viewer, the inner one becomes as tall as its content and swallows the mouse wheel without scrolling.
`HauptFenster` therefore turns off `IsDynamicScrollViewerEnabled` after every navigation.

**Changing texts:** wrap German text in `T("…")` (C#) or `{local:T '…'}` (XAML) and add the English text to
`Kern/Englisch.cs`. The tests report missing, unused, and untranslated texts.

## Build and test

```
bauen.cmd                                         -> ausgabe\AutoMute.exe (single file, needs the .NET 8 Desktop Runtime)
dotnet run --project tests -c Release             -> rule tests with simulated devices, translation check
pwsh -File tests\symbole-pruefen.ps1              -> all icon names exist in WPF-UI (XAML only checks at run time)
dotnet run --project tests\wechsel -- 3           -> live test: briefly switches the default microphone, AutoMute must mute it;
                                                     the original state is restored (needs two microphones)
dotnet run --project tests\kontext -- <name>      -> live test: does Windows report whether AutoMute or someone else
                                                     switched a device? Restores the state
pwsh -File tests\fenster-foto.ps1 -Seite Regeln -Ziel x.png   -> screenshot with a throwaway data folder
                                                     (-Beispiel: made-up devices, -Sprache de|en)
pwsh -File tests\scroll-test.ps1 -Seite GeraeteAlle           -> mouse wheel test (before/after picture)
pwsh -File tests\scroll-diagnose.ps1 -Seite GeraeteAlle       -> scroll areas via UI Automation
```

The test tools print German messages. If the environment variable `AUTOMUTE_DATEN` is set, AutoMute uses that
folder instead of `%LOCALAPPDATA%\AutoMute` and a separate single-instance lock, so tests don't disturb a running
installation. The mouse wheel test is unreliable while someone is using the PC (synthetic mouse input doesn't
arrive then); use `scroll-diagnose.ps1` in that case (page scrollable, visible part below 100%).

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Entfernen
```

Deletes the tasks and the Start menu entry and stops AutoMute. `%LOCALAPPDATA%\AutoMute` stays and can be deleted
by hand.

## Version 1

The first version (a single-file C# program for .NET Framework 4 that only muted everything on lock/sleep) is
available under the tag [`v1.0`](https://github.com/M3ph15t/winmute/tree/v1.0). The `einrichten.ps1` of version 2
replaces it; tasks and folder stay the same.

## License

MIT, see [LICENSE](LICENSE). WPF-UI is also licensed under MIT.
