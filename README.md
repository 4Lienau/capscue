# KeyTones for Windows

A small Windows tray utility inspired by [KeyTones for Mac](https://www.subclassed.com/keytones/keyboard-sounds-and-effects.html):
it plays a **distinct synthesized sound for each key group** while you type —
uppercase, lowercase, space bar, modifiers, and everything else — so you *hear*
mistakes like a stuck Caps Lock or an accidentally held Shift the moment they happen.

This is an unofficial, unaffiliated personal utility, not a port of the original app's code.

## Features

- **Per-group sounds** — uppercase letters ring noticeably brighter than lowercase,
  the space bar thumps low, modifiers tick softly.
- **Four knobs per group** — Pitch, Length, Damping, and Volume, with a Test button,
  just like the original. Sounds are synthesized in-app (a damped sine with a soft
  harmonic), so every combination of knobs works.
- **Triple-tap mute** — tap Ctrl three times quickly to toggle all sounds,
  with a rising/falling blip as confirmation.
- **Tame the Caps Lock key** — three modes: Normal, Disabled (the key does
  nothing), or **Acts as a Shift key** — holding Caps Lock shifts exactly like
  Shift does, ideal for keyboards where Caps Lock sits in Shift's blast radius.
  Non-normal modes also clear the caps state if it was already on. Applies
  while KeyTones is running; the key returns to normal on exit.
- **Tray app** — lives in the system tray; double-click for settings,
  right-click for mute / start-with-Windows / exit.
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

- Screen-border glow visual feedback
- Per-app enable/disable rules
- Importing custom sound files
- Siri/Shortcuts equivalents (a global hotkey beyond triple-tap Ctrl)

## License

MIT
