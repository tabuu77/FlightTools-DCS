# AH-64D Apache: KU / MPD notes for the waypoint loader

Researched 2026-12-02 (read-only). Sources:
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\AH-64D\entry.lua`
- `...\AH-64D\Cockpit\Scripts\devices.lua`, `command_defs.lua`, `clickabledata.lua`, `clickable_defs.lua`
- `...\AH-64D\Input\...\default.lua` (the module's own key bindings)
- `...\AH-64D\Doc\DCS AH-64D Flight Manual EN.pdf`, read with pdftotext. Page numbers are the manual's printed numbers.

## Unit type

`entry.lua`: `local flyable_ID = "AH-64D_BLK_II"`, `make_flyable(flyable_ID, ...)`. So the unit type is **`AH-64D_BLK_II`**.

Two seats: pilot (PLT, rear) and CPG (front). Both have a Keyboard Unit (KU) and two MPDs.

## Devices (devices.lua, counted)

| Device | id | Notes |
|---|---|---|
| KU_PLT | 29 | Pilot's keyboard |
| KU_CPG | 30 | CPG's keyboard |
| **KU_INPUT** | **31** | "for input and routing". The module's own key bindings send KU keys here, so they reach **whichever seat the player is in**. |
| MFD_PLT_LEFT / RIGHT | 42 / 43 | |
| MFD_CPG_LEFT / RIGHT | 44 / 45 | |
| **MFD_INPUT_LEFT / RIGHT** | **46 / 47** | Also routed to the player's seat, like the bindings |

The loader should use **KU_INPUT (31)** and **MFD_INPUT_LEFT (46)** (or RIGHT, 47) so it works from either seat without a seat setting. That's what DCS's own key bindings do (`cockpit_device_id = devices.KU_INPUT` / `devices.MFD_INPUT_LEFT`). Confirm in the cockpit that `performClickableAction` on these routing devices behaves the same as the bindings. If not, use 29/30 and 42-45 for the seat in use.

## Command ids

`start_command = 3000`, and `reset_counter()` before each table. All keys are `button_prototype` with `arg_value = 1`, so **press with 1 and release with 0**. The module's bindings use `value_down = 1.0`.

### KU (KU_commands)

| Key | id |
|---|---|
| CLR | 3001 |
| BKS (backspace) | 3002 |
| SPC | 3003 |
| ← / → | 3004 / 3005 |
| **ENTER** | **3006** |
| **A-Z** | **3007-3032** (letter = 3007 + index) |
| **1-9** | **3033-3041** (digit d = 3032 + d) |
| `.` | 3042 |
| **0** | **3043** |
| +/− sign | 3044 |
| `/` | 3045 |
| + − ÷ × | 3046-3049 |

### MPD pushbuttons (mpd_commands, same ids on every MPD device)

| Button | id |
|---|---|
| T1-T6 | 3001-3006 |
| R1-R6 | 3007-3012 |
| B6, B5, B4, B3, B2, **B1 (M, menu)** | 3013, 3014, 3015, 3016, 3017, **3018** |
| L6, L5, L4, L3, **L2**, **L1** | 3019, 3020, 3021, 3022, **3023**, **3024** |
| Asterisk | 3025 |
| VID / COM / A/C | 3026 / 3027 / 3028 |
| **TSD** (fixed action button) | **3029** |
| WPN | 3030 |
| (FCR comes next in the table) | |

Note that the B and L rows count **downwards** in the id order: **B6 = 3013** and **L1 = 3024**.

## Point database (manual p286-287)

- **Waypoints**: W01-W50 in the WPTHZ partition, **shared with Hazards** (H01-H50). So there are at most 50 waypoints plus hazards together.
- Control measures C51-C99; targets/threats T01-T50.
- The first 25 points in WPTHZ and TGT/THRT loaded from the DTC are "safe sets". STO can't overwrite them, but they can be deleted by hand.
- Each point has:
  - **IDENT**: a 1- or 2-character symbol code. For waypoints it must be one of **CC, LZ, PP, RP, SP, WP** (p295). Use **WP**.
  - **FREE** text: **up to 3 alphanumeric characters**. If left empty, it repeats the index (W01 and so on).
  - Coordinates in MGRS **or** lat/long degrees/minutes/decimals (**two decimals**). It's converted and stored both ways.
  - **Altitude** in **feet MSL**. It defaults to the terrain elevation (DTED) at the entered spot.

**Name limit for the Apache:** 3 characters (the FREE field). That's smaller than the Chinook's 9 and the Hog's 12.

## Adding a point with the KU (manual p295-298)

With the TSD on the left MPD:
1. **TSD** fixed action button (3029)
2. **POINT** = **B6** (3013)
3. **ADD** = **L2** (3023). Pressing it a second time turns ADD off again, so press it once only.
4. Point type **WP** = the first of L3-L6. The manual gives the order WP, HZ, CM, TG, so WP = **L3** (3022). It's the default when the TSD phase is NAV.
5. **IDENT>** = **L1** (3024). The KU now shows `IDENT:`.
6. KU: type `WP`, **ENTER** (3006). The KU moves on to `FREE:`.
7. KU: type up to 3 letters or digits (or nothing), **ENTER**. The KU moves on to `UTM LAT/LONG:`, filled in with the ownship's MGRS.
8. KU: **CLR** (3001), then type the lat/long **as one string with no spaces, decimal point or symbols**: `N421445E0420288` = N42°14.45' E042°02.88'. That's 2+4 digits for latitude, then 3+4 digits for longitude, with 2 decimals of a minute. Then **ENTER**.
9. `ALTITUDE:` comes up with the terrain elevation filled in. Either press **ENTER** to accept it, or **CLR**, type our feet MSL, then **ENTER**.
10. The point is stored as the next free W##. The ADD format stays up, so for the next point repeat from step 5 (IDENT>).

When finished, press ADD (L2) again to leave the ADD format.

- Each ENTER moves the KU on to the next prompt by itself, so no cursor moves are needed (much simpler than the F-16's dobber).
- If an entry is invalid, the KU scratchpad flashes, and any key just acknowledges it (p297). A wrong format would make the rest of the sequence go out of step, so check the format in the first test.

## Joining them into a route (optional)

The steps above only create the points (they show on the TSD). Putting them on a route uses TSD > RTE > ADD with the point index. That's not covered here; it can be added later if wanted.

## Open points for the first cockpit test

1. Do KU_INPUT (31) and MFD_INPUT_LEFT (46) work with `performClickableAction`, as they do for key bindings?
2. Is WP at L3 on the ADD page? (The manual lists WP, HZ, CM, TG on L3-L6.)
3. Lat/long: the manual's example has **two decimals of a minute** (`N421445`). Check whether more decimals are refused.
4. Which MPD should be used for the TSD? Use the left MPD (46) and switch it to TSD with the fixed button. The player's current page is lost, which is acceptable like the Chinook's screen setup.

## Deleting waypoints before Route (manual p292, p297, p303-305, p313)

The user decided that in the Apache, Route deletes the existing **W** points first, then adds the new ones from W01. Hazards, control measures and targets are left alone.

### 1) Deleting one point by index (p303-304)

1. **TSD** fixed action button (3029)
2. **POINT** = **B6** (3013)
3. **POINT>** = **L1** (3024). The KU opens for the point to review. Type the **index**, e.g. `W03` (KU W = 3029, 0 = 3043, 3 = 3035), then **ENTER** (3006). The point is now "reviewed" (shown in inverse video, with details in the Review Status window).
4. **DEL** = **L4** (3021). The DEL button becomes a YES/NO pair.
5. **YES** = **L3** (3022) confirms the delete. **NO** = **L4** (3021) cancels.

The manual's order is POINT> first, then DEL, then YES. p303 describes the DEL format as "Pressing the DEL button (VAB L4) displays the POINT sub-page in Delete format and replaces the DEL button with a two-button Grouped button confirmation". So the point being reviewed when DEL is pressed is the one that gets deleted.

IDs used: T-row/L-row from the mpd_commands table: L1 = 3024, L2 = 3023, L3 = 3022, L4 = 3021, B6 = 3013, TSD = 3029.

### 2) If the index doesn't exist

The manual gives one general KU rule (p297): if an entry "is invalid and cannot be accepted by the KU, the scratchpad display will flash. Any button on the KU may then be pressed to acknowledge the invalid entry condition".
- So after `W##` + ENTER for a point that doesn't exist, the KU flashes and waits. **Press KU CLR (3001)** to acknowledge it.
- Then **don't press DEL/YES** for that index. With nothing reviewed, DEL would have nothing to delete. Pressing it anyway should be harmless, but it's untested, so skipping it is safer.
- The loader can't see the flash, so it should always press CLR after the ENTER (harmless when the entry was fine) and then DEL, YES. **Test this:** what DEL/YES does when the review failed, and whether CLR after a successful review clears anything that matters.

### 3) "Delete all"

There is **no "delete all points of a type"** on the POINT page in the manual. The only "delete all" it describes is on the **RTE** page: removing all point files from a stored *route sequence* (p313). That doesn't delete the points themselves. So the points have to be deleted one by one.

### 4) Does the WP/HZ type selection matter for DEL?

No. DEL works on the **reviewed point**, chosen by its full index (W03, H05, C51, T04, as in the manual's examples, p304). The WP/HZ/CM/TG type buttons belong to the **ADD** format only (p295). Typing `W..` can only ever reach waypoints, so hazards and control measures are safe.

### 5) Does ADD then reuse W01?

- The ADD page shows the "Next Point File Entry", the index the next point will take (p295, item 6). STO uses the "next empty point file index of the selected type" (p305).
- The manual doesn't say outright that this is the **lowest** empty index, but the wording ("next empty") and the TSD map tools ("created within the first available index", p368-377) point that way.
- **W and H share numbers 1-50** (p287). If, say, H03 exists, a new waypoint can't be W03, and the loader's points move up by one.

**Suggested loader flow for N points:**
1. Delete only **W01..WN** (not all 50). Per index: L1, `W`+2 digits, ENTER, CLR, L4, L3. That's 8-9 presses each; deleting all 50 would add about half a minute.
2. Then ADD (L2), WP (L3), and add the N points as already described. They take W01..WN.
3. Any old waypoints above WN stay, the same as the "overwrite from the first slot" behaviour on the other jets.

**First cockpit test:** watch the "Next Point File Entry" on the ADD page after the deletes. It should read W01.
