# DCS controls (input bindings): backup and restore

Research for a "Backup / Restore controls" feature, 2026-12-02. Sources:
- the files in this PC's `Saved Games\DCS`
- this PC's registry
- the ED forum threads and other pages listed at the end

## Where DCS keeps bindings

All of it is under `Saved Games\DCS\` (older installs: `Saved Games\DCS.openbeta\`). Nothing in the DCS install folder holds the player's bindings.

| Path | What it is |
|---|---|
| `Config\Input\<module>\joystick\<Device name> {GUID}.diff.lua` | Bindings for one device in one aircraft or seat. Only the **differences** from the module's defaults: `keyDiffs` and `axisDiffs`, each with `added`, `removed` and `changed`, plus axis filters (curves, deadzone, invert). |
| `Config\Input\<module>\keyboard\Keyboard.diff.lua` | Keyboard. No GUID in the name. |
| `Config\Input\<module>\mouse\...`, `trackir\...`, `headtracker\...` | Other device types, same idea |
| `Config\Input\<module>\modifiers.lua` | Modifier keys for that module. Each entry names its device **with the GUID**, e.g. `"S-TECS MODERN THROTTLE STANDARD STEM  {6CC15030-...-800E-...}"`. |
| `Config\Input\disabled.lua` | Devices switched off in DCS (`devices = {}`) and the `pnp` flag |
| `Config\Input\UiLayer\...` | Bindings for the UI layer: general keys that work in every aircraft |
| `Config\Input\Default\...` | Bindings used when no module folder matches |
| `InputUserProfiles\*.diff.lua` | Profiles the player saved with **Save profile as** in the Controls screen. This is only the default folder; DCS itself never reads it. (This PC has 3 files there.) |
| `InputCommands\` | Only present with the Quaggles "Input Command Injector" mod and community keybinds. It adds extra commands. Back it up too if it exists. |

Module folder names are DCS's own internal names, not the display names. On this PC they include `A-10C II`, `CH-47F`, `FA-18C_hornet`, `AH-64D_BLK_II_PLT` and `F-16C_50`. Copy them as they are; never rename them.

An Input folder only appears for a module once the player has changed a binding there (Art-J, forum 333068).

### DCS already makes its own zip backups

This PC has `Config\Input-YYYY-MM-DD--HH-MM-SS.zip` files: 9 of them, from 2026-07-23 to 2026-11-08, each holding a full copy of `Config\Input` (145 entries in the newest).

The time on each zip is within a minute or two of a `dcs.log` rotation (for example zip 10-01 21:48:22 and log 10-01 21:47:51). So DCS seems to make them at start-up, probably after an update. No forum post or changelog I could reach documents this, so it is **an inference**.

These zips are good extra restore points to show in the app, read-only.

## Why copying the files back does not always work: device GUIDs

- The GUID in each joystick file name is the device's **DirectInput instance GUID**. Windows gives it out per device and per PC.
- It changes after a Windows reinstall, on a new PC, and sometimes after a driver or firmware update or a USB port change (forum 149308, forum 183421, a Steam thread, the tek604 repo).
- When it changes, DCS no longer finds the file. The bindings look gone, even though the file is still there.
- Modifiers that point at the old GUID show up **red** in the Controls screen (forum 149308: "All my red controls were modifier based").

On this PC the GUIDs are in the registry:

```
HKCU\System\CurrentControlSet\Control\MediaProperties\PrivateProperties\DirectInput\VID_xxxx&PID_yyyy\Calibration\<n>   value "GUID" (16 bytes)
```

Checked: each GUID decoded from this key matches the GUID in a binding file name.
- `VID_044F&PID_0402` (HOTAS Warthog stick) = `{6CC15030-6693-11F1-8015-444553540000}`
- `VID_16D0&PID_0A38` (MFG Crosswind) = `...-8001-...`
- `VID_231D&PID_012D` (S-TECS throttle) = `...-800E-...`

So the app can tell which physical device (USB VID/PID) each GUID belongs to **without starting DCS**. Two identical devices show up as Calibration\0, \1 and so on.

## Backing up the right way

1. Make sure DCS is **not running**. DCS writes these files when you press OK in Controls and when it exits.
2. Copy the whole `Config\Input` folder, plus `InputUserProfiles` and `InputCommands` if they exist, into a time-stamped zip.
3. **Also write a device map into the zip**, e.g. `devices.json`. For each GUID found in the file names, store the device name, VID/PID and Calibration index (from the registry key above). That is what makes an automatic restore possible on a new PC or after a Windows reinstall.
4. Optional, for a fuller backup: `Config\options.lua` (graphics and game options) and `Config\View\` (snap views).

## Restoring the right way

### Same PC, same devices (GUIDs unchanged)

1. Close DCS.
2. Rename the current `Config\Input` to something like `Input-before-restore-<date>`. Don't delete or merge: merging leaves stale files behind (flyawaysimulation guide).
3. Unpack the backup's `Input` folder into `Config`.
4. Start DCS and check Controls.

### New PC, Windows reinstall, or a device replaced (GUIDs changed)

There are two documented ways.

**A. The way DCS itself provides (safest, but by hand).** Use Options > Controls, then pick the aircraft. In each device's column, use **Load profile** with the old `.diff.lua`. DCS then saves it again under the new GUID (forum 149308 and the flyawaysimulation guide). Afterwards set the modifiers up again (they turn red), then press OK. This has to be done once per aircraft and per device, which is the main thing players complain about (forum 149308).

**B. Renaming files (what players do, and what the app can automate).** Rename the old GUID in the file name to the new one (forum 183421, the tek604 repo, the German forum thread 293412). The app can do it like this:

1. Close DCS.
2. Read `devices.json` from the backup (old GUID to VID/PID and Calibration index), and read the registry on this PC (VID/PID and Calibration index to new GUID). Match each old GUID to its new one.
3. If a device has no match (not plugged in, or no backup map), fall back to the device name. If several devices share the name, ask the player.
4. Rename each `* {OLD}.diff.lua` to `* {NEW}.diff.lua` in every module folder.
5. Replace `{OLD}` with `{NEW}` **inside** every `modifiers.lua`. This step is what stops modifiers turning red.
6. If DCS has already made a file for the new GUID (the player touched that device's bindings), keep that file aside as a backup instead of overwriting it silently (thread 293412 warns about two files with the same name).
7. Keep the original backup untouched. Only work on a copy.

Keyboard, mouse and UiLayer files have no GUID and can be copied straight over.

## Pitfalls

- **DCS updates** can rename or remove commands. A binding to a command that no longer exists is simply not used, so it may need rebinding (flyawaysimulation guide).
- **Duplicate axes:** DCS gives pitch, roll, rudder and thrust to every new device by default. After a restore with a new device, check that an axis isn't bound twice. This causes "jumping throttle" (flyawaysimulation guide). In the CH-47F file above, the player removed the default JOY_X and JOY_Y on the Crosswind pedals for this reason.
- **Different hardware model:** button numbers may not match. Only remap a GUID between identical devices (same VID/PID).
- **Virtual devices** (vJoy, Joystick Gremlin, TARGET) only come back if that software creates the device again first.
- **Not stored by DCS:** Windows calibration, device firmware and vendor software profiles (e.g. VKB, Virpil, Thrustmaster TARGET). These need backing up separately.
- **Never edit or copy anything while DCS is running.** DCS rewrites these files when it exits and would undo the restore.

## Sources

- ED forum 149308 "Backing up controls? Need help? Read HERE!" (read in the browser): copy Config\Input, then Load profile per device; GUIDs change on a Windows reinstall; red controls are modifiers. https://forum.dcs.world/topic/149308-backing-up-controls-need-help-read-here/
- ED forum 333068 "Where, exactly, are Joystick and Keyboard bindings stored?": Config\Input is what DCS manages and also holds modifiers; InputUserProfiles is the Save-profile folder; renaming is needed when GUIDs change; InputCommands comes from the Quaggles injector. https://forum.dcs.world/topic/333068-where-exactly-are-joystick-and-keyboard-bindings-stored-easy-backup/
- ED forum 183421 "Replacing Joystick with Exactly Same Type/Model": rename the .diff file to the new device ID; get the new ID by making one change in Controls. https://forum.dcs.world/topic/183421-replacing-joystick-with-exactly-same-typemodel-of-joystick-amp-keeping-bindings/
- ED forum 293412 (German) on renaming imported diff files to the new GUID (from a search snippet only). https://forum.dcs.world/topic/293412-habe-ein-problem-mit-der-erkennung-von-all-meinen-neu-importierten-diff-lua-files/
- tek604/SU-25t, "GUID Update" section (from a search snippet only). https://github.com/tek604/SU-25t
- flyawaysimulation, "export, import and back up DCS controller profiles" (2026): full-folder vs per-device backups, rename instead of merge, pitfalls. https://flyawaysimulation.com/ask/answers/import-export-back-up-dcs-controller-profiles/
- flightsimulatorlab, DCS controls setup: a changed device ID can orphan bindings. https://flightsimulatorlab.com/setup-guides/dcs-controls-setup/
- The ED forum search and some threads need a login, so they could not be read. Nothing official from ED documents the GUID handling.
