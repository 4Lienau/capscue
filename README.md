<div align="center">

# CapsCue

**Hear and see what you type.**

A small tray utility that plays a distinct sound for each kind of key, so a stuck
Caps Lock or an accidentally held Shift is obvious the moment it happens. Do you accidentally tap your Caps Lock key when you meant to tap Shift? This utility is for you!

[![Build](https://github.com/4Lienau/capscue/actions/workflows/build.yml/badge.svg)](https://github.com/4Lienau/capscue/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/4Lienau/capscue)](https://github.com/4Lienau/capscue/releases/latest)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
![.NET](https://img.shields.io/badge/.NET-8-512BD4)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

[Download](https://github.com/4Lienau/capscue/releases/latest) ·
[Features](#features) ·
[Screenshots](#screenshots) ·
[Privacy and security](#privacy-and-security) ·
[Build from source](#build-from-source)

</div>

---

CapsCue gives every keystroke a voice. Uppercase letters, lowercase letters, the space
bar, modifiers, and everything else each get their own synthesized sound and their own
screen-edge glow, so you notice typing mistakes by ear and by eye without looking at
the keyboard.

It is inspired by [KeyTones for Mac](https://www.subclassed.com/keytones/keyboard-sounds-and-effects.html).
This is an unofficial, unaffiliated personal project and not a port of the original
app's code.

<p align="center">
  <img src="Docs/soundboard.png" width="640"
       alt="The CapsCue Sound tab in dark mode: one row per key group, each with a sound picker and Pitch, Length, Damp and Volume knobs">
</p>

## Install

1. Download `CapsCue.exe` from the [latest release](https://github.com/4Lienau/capscue/releases/latest).
2. Run it. CapsCue appears in the system tray.
3. Double-click the tray icon to open the settings window.

There is no installer, no admin rights are needed, and no .NET install is required.
The download is about 160 MB because the .NET runtime is bundled into the single file.

**Requirements:** Windows 10 or 11, 64-bit.

> [!NOTE]
> The executable is not code-signed, so Windows SmartScreen may show "Windows protected
> your PC" the first time you run it. Choose **More info**, then **Run anyway**. To
> confirm the file is the one published here, compare its hash with the SHA-256 shown
> next to the file on the release page:
>
> ```powershell
> Get-FileHash .\CapsCue.exe -Algorithm SHA256
> ```
>
> If you would rather not run a downloaded binary, [build it from source](#build-from-source).

## Features

### Sound

- **Per-group sounds.** Uppercase letters ring noticeably brighter than lowercase, the
  space bar thumps low, and modifiers tick softly.
- **Sound presets.** Six built-in presets (Classic, Clicky, Knock, Wood Block, Bells,
  Bubbles) set all five groups at once. Duplicate a preset to make your own, then
  rename or delete it. Previous and next buttons step through the list, and Recall
  Default restores a built-in preset to its original sounds.
- **Sound picker.** Each row uses one of six synthesized sounds (Tone, Click, Knock,
  Wood block, Bell, Pop) or one of your own audio files (WAV, MP3, AIFF, FLAC, M4A or
  WMA). Use "Import sound file..." or drag a file onto the row. Imports are checked,
  copied to `%APPDATA%\CapsCue\sounds`, trimmed and level-matched, so every sound
  is equally loud at the same Volume.
- **Four knobs per group.** Pitch, Length, Damping and Volume sit on a mixer-style
  board. Pitch is in semitones and snaps to whole steps. Drag up or down, use the mouse
  wheel or arrow keys, hold Shift for fine adjustment, and double-click a knob to reset
  it (built-in presets only). Click a row name to hear that group. Turning Volume all
  the way down shows OFF and silences the group.
- **Low latency.** A WASAPI output stream stays open and pre-rendered buffers are mixed
  into it, so the sound lands with the keystroke. Overlapping keystrokes mix naturally
  instead of cutting each other off.

### Visual feedback

- **Screen-edge glow.** A soft band pulses along one edge of the screen on every
  keystroke. Each key group has its own color (uppercase defaults to a different color,
  so a stuck Caps Lock is visible as well as audible), on/off switch, fade-out time,
  height, width and position along the edge, plus a preview button.
- **Choose the edge and the display.** Show the glow on the primary display, all
  displays, a specific one, or whichever holds the active window. The glow is
  click-through, never takes focus, and works independently of mute.
- **Visual presets.** Six built-in looks (Classic, Left and Right, Subtle, Neon,
  Spotlight, Caps Alert) set the glow of all five groups at once. Duplicate, rename and
  delete work the same way as sound presets, and a preview button pulses each group in
  turn. Edge and display choices are separate from presets.

### Control

- **Per-app rules.** Exclude specific apps, or switch to an allow-list so CapsCue only
  works in the apps you pick. Manage the list on the Apps tab (choose from running apps
  or browse for an .exe), and toggle the app you are typing in from the tray menu.
  Rules silence both sound and glow but leave the Caps Lock options alone. Apps are
  matched by executable name, and some Microsoft Store apps run inside
  `ApplicationFrameHost.exe`, so they show up under that name.
- **Per-device settings.** Volume and visual feedback are remembered for each sound
  output device and switch automatically: quieter on laptop speakers, louder on
  headphones, glow only on speakers. Mute is global. CapsCue follows the Windows
  default output device and recovers when a device is unplugged.
- **Triple-tap mute.** Tap Ctrl, Shift or Alt three times quickly to toggle all sounds,
  with a rising or falling blip as confirmation. Pick the key on the Settings tab. The
  Windows key is not offered because each tap opens the Start menu.
- **Global shortcuts.** Optional system-wide key combinations toggle mute and visual
  feedback. A combination already taken by another program is rejected.
- **Caps Lock modes.** Normal, Disabled (the key does nothing), or Acts as a Shift key,
  where holding Caps Lock shifts exactly like Shift does. The non-normal modes also
  clear the caps state if it was already on. This applies while CapsCue is running,
  and the key returns to normal on exit.
- **Light and dark theme.** Switch with the sun and moon buttons on the Settings tab.
  On first run CapsCue follows your Windows app theme.
- **Tray app.** Double-click the tray icon for settings. Right-click for settings,
  mute, visual feedback, start with Windows, and exit.

## Screenshots

| Vision | Apps | Settings |
|---|---|---|
| <img src="Docs/vision.png" width="270" alt="The Vision tab in dark mode: screen and edge choices, and a glow color, fade-out, height, width and position for each key group"> | <img src="Docs/apps.png" width="270" alt="The Apps tab in dark mode: a choice between all apps except excluded ones or allowed apps only, and the list of excluded applications"> | <img src="Docs/settings.png" width="270" alt="The Settings tab in dark mode: the light and dark toggle, triple-tap mute, shortcuts, Caps Lock mode and the list of sound output devices"> |

## Privacy and security

CapsCue uses a global low-level keyboard hook (`WH_KEYBOARD_LL`), the same Windows
mechanism used by every keystroke-sound and hotkey utility. Here is exactly what it
does with it:

- Each keystroke is classified into a group (uppercase, lowercase, space, modifier or
  other) and immediately discarded. **Nothing is logged, stored or transmitted.**
- The app makes no network connections at all.
- It runs as a normal user and never asks for admin rights.
- It writes to two places only: `%APPDATA%\CapsCue` (your settings and imported
  sounds) and, if you turn on start with Windows, one value under the current user's
  `Run` registry key.

Because the same hook mechanism is what keyloggers use, some corporate
endpoint-protection tools flag unsigned apps that install one. If yours does, the source
here is short enough to audit and build yourself.

## Code signing policy

Releases are not signed yet. CapsCue is applying for free code signing through the
SignPath Foundation program for open source projects. This is the policy that signed
releases will follow.

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by
[SignPath Foundation](https://signpath.org).

- **Committers and reviewers:** [Chris Lienau](https://github.com/4Lienau)
- **Approvers:** [Chris Lienau](https://github.com/4Lienau)

Every release is built from this repository by GitHub Actions on GitHub-hosted runners,
and each signing request is approved by hand before the signed file is published.

**Privacy:** This program will not transfer any information to other networked systems
unless specifically requested by the user or the person installing or operating it. See
[Privacy and security](#privacy-and-security) for details.

## Build from source

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then run:

```powershell
dotnet publish src/CapsCue/CapsCue.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The result is `publish\CapsCue.exe`. Every push to `main` also runs this build in
[GitHub Actions](https://github.com/4Lienau/capscue/actions) and attaches the
executable to the run as an artifact.

## Uninstall

1. Right-click the tray icon and turn off start with Windows, if you enabled it.
2. Choose Exit from the same menu.
3. Delete `CapsCue.exe`.
4. Delete the `%APPDATA%\CapsCue` folder to remove your settings and imported sounds.

## Differences from the Mac original

Voice control and Shortcuts automation from the Mac version have no direct equivalent
on Windows. The global shortcuts cover the same actions.

## Acknowledgments

- [KeyTones for Mac](https://www.subclassed.com/keytones/keyboard-sounds-and-effects.html), the inspiration for this project.
- [NAudio](https://github.com/naudio/NAudio) (MIT), used for audio output and decoding.

## License

[MIT](LICENSE)
