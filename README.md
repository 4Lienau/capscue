# KeyTones for Windows

A small Windows tray utility inspired by [KeyTones for Mac](https://www.subclassed.com/keytones/keyboard-sounds-and-effects.html):
it plays a **distinct synthesized sound for each key group** while you type —
uppercase, lowercase, space bar, modifiers, and everything else — so you *hear*
mistakes like a stuck Caps Lock or an accidentally held Shift the moment they happen.

This is an unofficial, unaffiliated personal utility, not a port of the original app's code.

## Features

- **Per-group sounds** — uppercase letters ring noticeably brighter than lowercase,
  the space bar thumps low, modifiers tick softly.
- **Sound presets**: six built-in presets (Classic, Clicky, Knock, Wood Block, Bells,
  Bubbles) set all five groups at once. Duplicate a preset to make your own, then rename
  or delete it. Previous and next buttons step through the list, and Recall Default
  restores a built-in preset to its original sounds.
- **Visual presets**: six built-in looks (Classic, Left and Right, Subtle, Neon,
  Spotlight, Caps Alert) set the glow of all five groups at once. Duplicate a preset to
  make your own, then rename or delete it. Previous and next buttons step through the
  list, a preview button pulses each group in turn, and Recall Default restores a
  built-in look. Edge and Screen are separate from presets.
- **Sound picker**: each row picks one of six synthesized sounds (Tone, Click, Knock,
  Wood block, Bell, Pop) or one of your own audio files, through "Import sound file..." or
  by dragging a file onto the row. Imports are checked, copied to
  `%APPDATA%\KeyTonesWin\sounds`, trimmed and level-matched, so every sound is equally
  loud at the same Volume.
- **Four knobs per group**: Pitch, Length, Damping, and Volume, as rotary knobs on a
  mixer-style board. Pitch is in semitones and snaps to whole steps. Drag up or down,
  use the mouse wheel or arrow keys, hold Shift for fine adjustment, and double-click a
  knob to reset it (built-in presets only). Click a row name to hear that group. Turning
  Volume all the way down shows OFF and silences the group. Sounds are synthesized
  in-app, so every combination of knobs works. The window has Sound, Vision, Apps, and
  Settings tabs.
- **Screen-edge glow**: a soft band pulses along one edge of the screen on every
  keystroke. Each key group has its own color (uppercase defaults to a different
  color, so a stuck Caps Lock is visible as well as audible), on/off switch,
  fade-out time, height, width and position along the edge, plus a preview button.
  Choose the edge and the display: the primary one, all displays, a specific one, or
  whichever holds the active window. The glow is click-through, never takes focus,
  and works independently of mute.
- **Per-app rules**: exclude specific apps, or switch to an allow-list so KeyTones
  only works in the apps you pick. Manage the list on the Apps tab (choose from
  running apps or browse for an .exe), and toggle the app you are typing in from the
  tray menu. Rules silence both sound and glow but leave the Caps Lock options
  alone. Apps are matched by executable name, and some Microsoft Store apps run
  inside `ApplicationFrameHost.exe`, so they show up under that name.
- **Per-device settings**: volume and visual feedback are remembered for each sound
  output device and switch automatically (for example, quieter on laptop speakers,
  louder on headphones, glow only on speakers). Mute is global and applies to every
  device. KeyTones follows the Windows default output device and recovers when a
  device is unplugged. The Settings tab lists the known devices.
- **Triple-tap mute** — tap Ctrl, Shift or Alt three times quickly to toggle all
  sounds, with a rising/falling blip as confirmation. Pick the key on the Settings
  tab. The Windows key is not offered because each tap opens the Start menu.
- **Global shortcuts**: optional system-wide key combinations to toggle mute and to
  toggle visual feedback, set on the Settings tab. A combination already taken by
  another program is rejected.
- **Tame the Caps Lock key** — three modes: Normal, Disabled (the key does
  nothing), or **Acts as a Shift key** — holding Caps Lock shifts exactly like
  Shift does, ideal for keyboards where Caps Lock sits in Shift's blast radius.
  Non-normal modes also clear the caps state if it was already on. Applies
  while KeyTones is running; the key returns to normal on exit.
- **Tray app** — lives in the system tray; double-click for settings,
  right-click for settings / mute / visual feedback / start-with-Windows / exit.
- **Low latency** — a WASAPI output stream stays open and pre-rendered buffers are
  mixed into it, so the click lands with the keystroke. Overlapping keystrokes mix
  naturally instead of cutting each other off.
- Settings persist to `%APPDATA%\KeyTonesWin\settings.json`.

## Getting it

Grab `KeyTonesWin.exe` from the latest [Actions run](../../actions) artifact or from
[Releases](../../releases). It is a self-contained single file — no .NET install needed.
Run it; it appears in the system tray. No installer, no admin rights.

To build yourself: install the .NET 8 SDK and run

```
dotnet publish src/KeyTones/KeyTones.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## Privacy & antivirus note

The app uses a global low-level keyboard hook (`WH_KEYBOARD_LL`) — the same Windows
mechanism used by every keystroke-sound and hotkey utility. Each keystroke is
classified into a group (uppercase / lowercase / space / modifier / other) and
immediately discarded; **nothing is logged, stored, or transmitted**, and the app
makes no network connections at all. Because the hook mechanism is also what
keyloggers use, some corporate endpoint-protection tools flag unsigned apps that
install one — if yours does, the source here is short enough to audit and build
yourself.

## Not yet implemented (vs. the Mac original)

- Voice control and Shortcuts automation from the Mac version have no direct equivalent; the global shortcuts cover the same actions.

## License

MIT
