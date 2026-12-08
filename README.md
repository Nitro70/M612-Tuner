# M612 Tuner

A settings editor for one mouse: the **Redragon M612RGB-PRO** (USB ID `3554:F55E`, 2.4 GHz receiver `3554:F5D5`). It reaches settings that Redragon's own "Mouse Drive" app hides or limits, and it is built to not put the mouse at risk.

**It only works with the M612RGB-PRO.** It is not a general Redragon tool. Other Redragon mice use other chips, other settings layouts or other firmware, and the program refuses to write to anything it was not tested on (see [Safety](#safety)).

One exe for 64-bit Windows 10 or 11. Nothing to install, no .NET needed, **no driver and no admin rights**: the mouse's settings channel is a plain HID device that Windows already lets normal programs talk to.

Not affiliated with or endorsed by Redragon.

![DPI page](docs/dpi.png)

## What it does beyond Redragon's app

| Setting | Redragon's app | M612 Tuner |
|---|---|---|
| DPI stages | 1 to 5 | 1 to 8 (the firmware has 8 slots) |
| DPI values | 200 to 8000 in 100 or 200 steps | about 100 to 8000 in the sensor's own steps (about 38 DPI, 76 above 4000) |
| X and Y DPI | always equal | separate per stage |
| Rapid fire | 10 ms or slower, 0 to 3 shots | 1 ms or slower, 0 to 255 shots, on any button |
| Mouse-click buttons | one button each | any combination (for example Left + Right together) |
| Key combos | up to 3 entries | any modifiers plus up to 2 keys, F13 to F24 included |
| DPI lock (sniper) | 100 to 1200 | 100 to 4000 |
| Click debounce | 0 to 20 ms | 0 to 100 ms |
| DPI light brightness | 10 steps | 1 to 255 |
| Lights-off timer | 11 fixed choices | any 10 s step up to 2550 s |
| Macro delays | 10 ms or more | 0 to 65535 ms, up to 70 steps, records keys and mouse buttons |
| Hidden sensor options | hidden for this sensor | lift-off, motion sync, angle snapping, ripple control, power mode, sleep (the firmware may ignore them) |

Over the USB cable this mouse always reports at 125 Hz. The firmware's USB descriptor fixes that rate and no setting changes it, so rapid fire tops out near 62 clicks a second whatever the timing.

![Buttons page](docs/buttons.png)

## Safety

- **Only safe commands exist in the program.** It can send the session opener Redragon's app sends on connect, read requests, settings writes and Redragon's own factory reset. Firmware-update mode, the chip's test mode, changing the USB ID or name and serial-number writes are not in the code at all (`src/Device/Protocol.cs`, `SafeCommands`).
- **Writes stay inside the known settings layout.** Every packet is checked against the areas Redragon's own software writes (`src/Device/FlashLayout.cs`). The parts of the settings memory whose purpose is unknown are never written.
- **Every write is read back** and compared. A write that does not stick is reported.
- **List values stay on Redragon's lists.** Light effects, report rates, button types and the hidden sensor options only take values Redragon's software uses. Only plain numbers (timings, counts, DPI, colours, brightness) go past their app's limits.
- **Only on the firmware it was tested on.** Writing needs the mouse to answer the identity check correctly and to run firmware 3.13. Anything else opens read-only.
- **Backups.** The first time it sees the mouse, before anything is written, it saves a full copy of all 6912 bytes of settings memory to `%LOCALAPPDATA%\M612Tuner\backups\`. Every Apply also saves a `before-apply` backup (the newest 30 are kept). Backups carry a SHA-256, so a damaged file is refused. Restoring writes back only what differs.
- **Keep or undo.** After every Apply a 15 second "Keep these settings?" dialog undoes the change by itself if nobody answers. Enter keeps.
- **Checks before Apply.** At least one button must keep a left click, key combos and macros must not be empty, and DPI stages must be in range.
- **If an Apply fails part way**, it re-reads the mouse, puts the previous settings back by itself and keeps your edits as pending. Buttons that gain a left click are written first, so a half-finished write never leaves you without one.
- Factory reset only runs over the USB cable, and nothing is written while Redragon's app is running.

## Status

Tested on one M612RGB-PRO, over the USB cable, firmware 3.13: reading every setting, and writing a single value, a DPI colour, the light bar, a key combo, a macro and a button function, each read back and then undone. Afterwards the mouse matched its original backup byte for byte.

Not tested yet:

- the 2.4 GHz receiver,
- the factory reset button (it would have wiped the test mouse),
- what a remapped button actually sends when pressed (the stored bytes were checked, not the presses),
- whether the hidden sensor options change anything on this sensor.

Use it at your own risk. The safety checks above are there so a mistake can be undone, but this is unofficial software talking to a mouse's settings memory.

## Using it

Run `M612Tuner.exe`. It finds the mouse (cable or receiver), reads its settings and shows them. Change things, press **Apply to mouse**, try the mouse, press **Keep**.

The exe is not code-signed, so Windows SmartScreen may warn the first time. **More info** then **Run anyway** starts it.

`M612Tuner.exe --demo` opens the window with example settings and no mouse, to look around.

Command-line checks (no window):

```
M612Tuner.exe --selftest            offline checks of the encoders and safety guards
M612Tuner.exe --ui-selftest         drives the real pages offline and checks the bytes they produce
M612Tuner.exe --dump                reads the mouse (read-only) and prints its settings
M612Tuner.exe --backup              saves a full backup
M612Tuner.exe --roundtrip-test      writes one light-bar value, checks it, puts it back
M612Tuner.exe --screenshot DIR      renders every page to PNG off-screen (add --demo for example settings)
```

Add `--out FILE` to save the report, `--trace` to print raw packets.

![Lighting page](docs/lighting.png)

## Building

Needs the .NET 10 SDK.

```
dotnet publish src -c Release -r win-x64 -o publish
```

That gives one self-contained `publish/M612Tuner.exe`.

## Where the protocol comes from

From [redragon-m612-pro-re](https://github.com/Nitro70/redragon-m612-pro-re): the settings layout, checksums and write format were decompiled from Redragon's `HIDUsb.dll` and confirmed on the mouse.

## License

MIT, see [LICENSE](LICENSE).
