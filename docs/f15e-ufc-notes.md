# F-15E Strike Eagle (RAZBAM): UFC notes for the waypoint loader

Researched 2026-12-02 (read-only), right after the module was installed. Sources:
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\F-15E\entry.lua`
- `...\F-15E\Cockpit\devices.lua`, `command_defs.lua`, `clickabledata.lua`, `clickable_defs.lua`. This module keeps them in `Cockpit\`, not `Cockpit\Scripts\`.
- `...\F-15E\Input\...\default.lua` (the module's own key bindings)
- `...\F-15E\Doc\F-15E Manual EN ver 1.7.pdf`, read with pdftotext. Page numbers are the manual's printed numbers.
- web search snippets (ED forum 329277 "How to edit Steer Point 1?", 331176; Chuck's Guides F-15E). They agree with the manual: you can't edit the selected steerpoint, and B (SHF 3) is the base point.

## Unit type

`entry.lua`: `make_flyable("F-15ESE", ...)`. So the unit type is **`F-15ESE`** (not "F-15E").

Two seats: pilot (front) and WSO (rear). **Both have a full UFC.** The manual says either crew member can enter points (p265).

## Devices: careful, the comments in devices.lua are wrong

From `NAVPOD` onward, the `-- nn` comments in `devices.lua` are one too high: NAVPOD is 50 and the next line says 52. Counting the `counter()` lines gives:

| Device | real id | (comment says) |
|---|---|---|
| **UFCCTRL_FRONT** | **56** | 57 |
| **UFCCTRL_REAR** | **57** | 58 |

The file also warns: "Changing those requires updating comm.lua as device ids are hardcoded".

The rear UFC uses the **same `ufc_commands`** as the front (e.g. `PTN_1293` = `UFC_PB_1` on `UFCCTRL_REAR`).

The loader needs a front/rear choice, like the Chinook's seat switch, because nothing routes keys to "the player's seat" here. **Front should be the default.**

## Command ids (command_defs.lua `ufc_commands`, explicit `start_command + n`)

All keys are `default_button`, and the module's bindings use `value_down = 1.0`. So **press with 1 and release with 0**.

| Key | id | Notes |
|---|---|---|
| PB 1-9 | 3001-3009 | |
| **PB 10** | **3010** | `UFC_PB_0` is labelled "Push button 10" |
| A/1 | 3020 | |
| **N/2** | **3021** | SHF + this = N |
| B/3 | 3022 | SHF + this = B (base point) |
| MARK | 3024 | |
| **W/4** | **3025** | SHF + this = W |
| M/5 | 3026 | |
| **E/6** | **3027** | SHF + this = E |
| I/P | 3028 | |
| `.` | 3029 | |
| :/7 | 3030 | |
| **S/8** | **3031** | SHF + this = S |
| C/9 | 3032 | |
| **SHF** | **3033** | |
| A/P | 3034 | |
| **CLR** | **3035** | |
| -/0 | 3036 | |
| **DATA** | **3037** | |
| **MENU** | **3038** | |

The others (presets, volumes, brightness, EMIS LMT, guard keys, UHF switches) are 3011-3019, 3023 and 3039-3056, and aren't needed.

**Digits:** 1 = 3020, 2 = 3021, 3 = 3022, 4 = 3025, 5 = 3026, 6 = 3027, 7 = 3030, 8 = 3031, 9 = 3032, 0 = 3036.

**UFC pushbutton layout** (p255 figure): the left column is **PB 1-5 from top to bottom**, and the right column is **PB 10-6 from top to bottom** (10 opposite 1, 9 opposite 2, and so on).

## Routes and points (p252-254)

- Three routes **A, B, C**. The manual (ver 1.7) says that **only route A is enabled** in Early Access.
- Steerpoints are numbered with the route letter (1A, 2A, ...). There are also target points (`n.`), aim points (`n.1-n.7`), offset points (`n.01-n.07`), IPs, the base point **B** (home plate, shared by all routes) and bullseye.
- **Maximum number of steerpoints: not stated** in the parts of the manual I read. Check in the cockpit (it doesn't matter for normal use).

## Entering a steerpoint by lat/long + elevation (p255-257, p265-266)

The **Point Data submenu** opens with **PB 10 on UFC MENU 1 or DATA 1 with an empty scratchpad** (p255). Pressing DATA once brings up DATA 1 (p258).

Keys there:
- **PB 1**: the sequence point being edited. A number in the scratchpad + PB 1 jumps to that point. **If it doesn't exist, PB 1 creates it** with N0000000 E00000000 and 99999 ft, and adds it to the route (p255, p265-266).
- **PB 2**: latitude. **SHF, then 2 (N) or 8 (S)**, then **7 digits DDMMmmm** (degrees, minutes, thousandths), then **PB 2**. Fewer digits are padded with zeros (p256, p266).
- **PB 3**: longitude. **SHF, then 6 (E) or 4 (W)**, then **8 digits DDDMMmmm with the leading 0**, then **PB 3**. The manual's example "E 36 41.690" is typed as `SHF E 0364169` (7 digits typed, padded to 0364169**0**). A missing leading 0 is refused: the scratchpad blinks (p256, p266).
- **PB 7**: elevation in **feet**, 1-59,999 (a negative value needs `-` first). Typed digits, then **PB 7** (p257).
- The **currently selected steerpoint's coordinates can't be changed** (p256; also forum 329277). So the loader must either:
  - **add new points after the last existing one** (the safest choice), or
  - select the base point B first (`SHF 3`, PB 10 on DATA 1/MENU 1) and then edit 1A, 2A and so on.

Keystrokes for adding N new steerpoints after the existing route (front UFC = device 56):
1. **CLR** (3035) ×2. Empty the scratchpad.
2. **DATA** (3037). DATA 1 (check this: a second press may go to DATA 2).
3. **PB 10** (3010) with an empty scratchpad. Point Data submenu.
4. For each point, with the number n = (highest existing steerpoint + 1, + 2, ...):
   1. type n (digits), **PB 1** (3001). This creates steerpoint nA at 0N 0E.
   2. **SHF** (3033), **2** or **8**, the 7 latitude digits, **PB 2** (3002)
   3. **SHF**, **6** or **4**, the 8 longitude digits, **PB 3** (3003)
   4. the elevation digits, **PB 7** (3007)
5. At the end: **MENU** (3038) or CLR to leave.

**About "highest existing + 1":** the loader can't read the UFC. The manual says that if the typed number is 2 or more above the highest existing steerpoint, the computer creates exactly that number (typing 23 makes SP 23, not SP 3; p266). So a safe approach is to start the new points at a **fixed high number the player chooses** (for example 20) and count up. Then the mission route is never touched, and the numbers are known. Otherwise the player has to give the next free number.

**Names:** F-15E steerpoints have **no name field**, so the name box doesn't apply here, the same as the F-16.

## Open points for the first cockpit test

1. Does one DATA press always land on DATA 1? Or is MENU (MENU 1) + PB 10 more reliable?
2. Is the latitude really 7 digits (DDMMmmm)? The example in the manual is a longitude.
3. Do the front and rear UFCs both respond to `performClickableAction` from either seat in single player?
4. Is there a limit on steerpoint numbers (e.g. up to 99)?
5. Does a point created at a high number (e.g. 20A) join the route line on the TSD, or does it hang off the end with a line from the last point? The manual says new points are added to the flight plan.
