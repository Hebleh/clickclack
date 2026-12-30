# ClickClack

A small auto clicker for Windows that can also press keys. One window, one exe of about 60 KB, nothing to install.

![ClickClack's window](screenshot.png)

## Download

Get `ClickClack.exe` from the [latest release](https://github.com/Hebleh/clickclack/releases/latest) and run it. It needs Windows 10 or 11.

The exe is not code-signed, so Windows SmartScreen may warn you the first time. If you would rather not trust a download, [build it yourself](#build): it takes one command.

## Use

1. Set the click interval.
2. Choose **Mouse**, or choose **Keyboard** and click the *Key to press* box, then press the key you want. Combinations such as Ctrl+Shift+X work too.
3. Press **F6** to start, and F6 again to stop.

| Option | What it does |
| --- | --- |
| Random offset | Varies every interval by up to this many milliseconds, either way |
| Click type | Single or double, for keys as well as mouse buttons |
| Click repeat | Stop after a number of clicks, or run until you stop it |
| Cursor position | Click wherever the cursor is, or always at one picked spot |
| Hotkey setting | Change F6 to another key |
| Record & Playback | Record mouse and keyboard input, replay it at 0.5x to 8x, and save it to a file |

Good to know:

- Keys go to whichever window is active. While that is ClickClack itself, it waits, so you can press Start and then switch to the window you want.
- If another program already uses F6, ClickClack takes the next free key (F7, F8...) and shows it on the Start and Stop buttons.
- Windows blocks the hotkey, clicks and keys while a program that runs as administrator is active. ClickClack notices, and when you switch back to it, it offers to restart as administrator.
- Clicks and keys are held for up to 35 ms, so that games which check input once per frame see them.
- A recording contains every key you press while recording, passwords included. It stays in memory unless you save it.
- Settings are kept in `%APPDATA%\ClickClack\settings.ini`.
- Some games forbid auto clickers. Check the rules before you use one.

## Build

Run `build.cmd`. It uses the C# compiler that comes with Windows, so there is no SDK to install.

## Credits

The layout follows [OP Auto Clicker](https://www.opautoclicker.com). ClickClack is a separate program, written from scratch and not affiliated with it.

[MIT License](LICENSE)
