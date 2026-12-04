# A-10C II CDU notes

Research for adding the A-10C II to the waypoint loader. Read from the local DCS install on 2026-12-02. Nothing in the install was changed.

## Files read

- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\A-10C_2\entry.lua`
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\A-10C_2\Cockpit\Scripts\devices.lua`
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\A-10C_2\Cockpit\Scripts\command_defs.lua`
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\A-10C_2\Cockpit\Scripts\clickabledata.lua`

The flight manual (`Doc\DCS A-10C II Flight Manual EN.pdf`) is also in the install, if we need the CDU page layouts later.

## Unit type

- `entry.lua`: `make_flyable('A-10C_2', ...)` and `type = "A-10C_2"`. Use `A-10C_2` as the player unit type (`LoGetSelfData().Name` / `DCS.getPlayerUnitType()`). In a Lua pattern, match it with `"A%-10C_2"`.
- Display names: "A-10C II Tank Killer", short name "A-10C II".
- Single seat, so there is one CDU (no left/right seat switch like the CH-47F).

## Device ids (devices.lua)

| Device | id |
|---|---|
| MFCD_LEFT | 2 |
| MFCD_RIGHT | 3 |
| UFC | 8 |
| CDU | 9 |
| NAVIGATION_COMPUTER | 21 |
| AAP (Auxiliary Avionics Panel: CDU page select knob, CDU power) | 22 |

## Command ids

`command_defs.lua`: `start_command = 3000` and `Button_N = start_command + N`. So the command id is 3000 + N, the same scheme the CH-47F loader uses. Press with `GetDevice(9):performClickableAction(cmd, 1)` and release with `0`.

### CDU keys (device 9)

The CDU's four left and four right line select keys are labelled LSK 3/5/7/9 (the rows they point at). They are not L1 to L4 on the page.

| Key | Button_N | Command id | Notes |
|---|---|---|---|
| LSK 3L | 1 | 3001 | |
| LSK 5L | 2 | 3002 | |
| LSK 7L | 3 | 3003 | |
| LSK 9L | 4 | 3004 | |
| LSK 3R | 5 | 3005 | |
| LSK 5R | 6 | 3006 | |
| LSK 7R | 7 | 3007 | |
| LSK 9R | 8 | 3008 | |
| SYS | 9 | 3009 | System page |
| NAV | 10 | 3010 | Navigation page |
| WP | 11 | 3011 | WP MENU page |
| OSET | 12 | 3012 | Offset page |
| FPM | 13 | 3013 | FPMENU (flight plan menu) page |
| PREV | 14 | 3014 | Previous page |
| 1 to 9 | 15 to 23 | 3015 to 3023 | Digit d = 3014 + d |
| 0 | 24 | 3024 | |
| . (PNT) | 25 | 3025 | |
| / (SLASH) | 26 | 3026 | |
| A to Z | 27 to 52 | 3027 to 3052 | Letter = 3027 + (letter − 'A') |
| V1 | 53 | 3053 | No function |
| V2 | 54 | 3054 | No function |
| MK | 55 | 3055 | Creates an overhead mark point (avoid) |
| BCK | 56 | 3056 | Erases one character; hold to keep erasing |
| SPC | 57 | 3057 | Inserts a space |
| CLR | 58 | 3058 | Erases the whole scratchpad |
| FA | 59 | 3059 | Fault acknowledge |
| BRT − (DIM) | 60 | 3060 | Rocker, pressed with −1 |
| BRT + | 61 | 3061 | |
| PG UP | 62 | 3062 | Page rocker up |
| PG DN | 63 | 3063 | Page rocker down, pressed with −1 |
| BLANK L | 64 | 3064 | Scrolls waypoint names during search, pressed with −1 |
| BLANK R | 65 | 3065 | Scrolls waypoint names during search |
| + | 66 | 3066 | +/− rocker, increments the +/- field |
| − | 67 | 3067 | +/− rocker, decrements, pressed with −1 |

The rockers (BRT, PG, BLANK, +/−) share one cockpit argument per rocker. In `clickabledata.lua` the down or left half is a `default_button` with value −1, `{-1.0, 0.0}`. So it is pressed with `performClickableAction(cmd, -1)`, not `1`, and released with `0`.

### Other

| Control | Device | Button_N | Command id |
|---|---|---|---|
| CDU Page Select knob (4 positions) | AAP (22) | 4 | 3004 |
| CDU Power On/Off | AAP (22) | 5 | 3005 |

## Differences from the CH-47F loader (for the next step)

- Different numbering: the CH-47F's digits are Button_10 + d and letters 23 + i. The A-10C II's are 14 + d and 27 + i. Use a separate key table per aircraft.
- The CDU is always device 9, so the seat setting does not apply.
- The left and right MFCDs are devices 2 and 3 (bezel button numbers not checked yet).
- Not covered here and still needed before writing the loader: the WP / WAYPOINT page and flight plan (FPM) key sequences, and the lat/long entry format the CDU accepts. Check these in the flight manual PDF and in the cockpit.

## CDU procedures (A-10C II flight manual)

Source: `Mods\aircraft\A-10C_2\Doc\DCS A-10C II Flight Manual EN.pdf`. Page numbers are the manual's printed page numbers. I extracted the text with `pdftotext -layout`.

### How the manual names keys

On each CDU page the manual numbers the rows 1 to 10, so it calls the keys L3/L5/L7/L9 and R3/R5/R7/R9. Line 10 is the scratchpad (p277, p300).

| Manual | Our name | Command id |
|---|---|---|
| L3 | LSK 3L | 3001 |
| L5 | LSK 5L | 3002 |
| L7 | LSK 7L | 3003 |
| L9 | LSK 9L | 3004 |
| R3 | LSK 3R | 3005 |
| R5 | LSK 5R | 3006 |
| R7 | LSK 7R | 3007 |
| R9 | LSK 9R | 3008 |

The tutorial chapter sometimes gives "OSB n" numbers instead (p555). Those are the MFCD CDU-repeater buttons, not CDU keys, so ignore them for key presses.

### Waypoint database (p202)

- Up to 2,077 points in all. Mission waypoints are 0 to 40 on p202, but p286 says "0 through 50"; navigation waypoints (database) are 51 to 2050 (p286, p435); markpoints are A to Z (A to Y usable, Z = weapon release).
- Waypoint 0 is normally the takeoff point (p202, p566).
- Up to 20 flight plans, 40 waypoints each (p202, p299).
- Pages are reached with the AAP PAGE knob in OTHER, then the CDU function key (p276, p299).

### (1) Creating a new mission waypoint from lat/long

WP MENU page (WP key, 3011), p276-277:

| Key | Command id | Function |
|---|---|---|
| L3 | 3001 | STEERPOINT page |
| L5 | 3002 | ANCHOR PT page |
| R3 | 3005 | WAYPOINT page. The first press shows the first waypoint in the database (not 0). |
| R5 | 3006 | FROM PT page |

WAYPOINT page 1, p285-287:

| Key | Command id | Function |
|---|---|---|
| L3 | 3001 | Select a waypoint: number 0 to 2050, or letter A to Z for a mark, typed in the scratchpad (p285). A bad entry gives "CDU INPUT ERR" until CLR. |
| R3 | 3005 | Identifier (name), up to 12 alphanumeric characters. If the shown point is a mission waypoint (0 to 50) or a mark (A to Z) and the name is not already in the database, it **renames** the shown point. If the name exists, it jumps to that point instead. On a navigation point (51 to 2050) it gives CDU INPUT ERR (p285-286). |
| L5 | 3002 | Elevation (EL), feet MSL, −1000 to +32767. The entry goes in as positive; a second press flips the sign (p286). |
| R5 | 3006 | DTOT (desired time on target) |
| R7 | 3007 | **Copy**: copies the shown waypoint to the next free mission waypoint slot, whose number is shown next to the target symbol (p287, p553). |
| R9 | 3008 | Coordinate format rotary: L/L (the default) or UTM (p287) |
| L7 | 3003 | Latitude in L/L mode: "degrees, minutes and thousandths of a minute" (p287) |
| L9 | 3004 | Longitude in L/L mode, same format (p287) |

Procedure in the manual (p552-553): open the WAYPOINT page, press the copy key (R7) to make a new mission waypoint in the next free slot, then type each value in the scratchpad and press the key next to it: elevation, latitude, longitude, name.

Key plan for one point (from the manual, not tested in the cockpit yet):
1. CLR (3058), then WP (3011), then R3 (3005) to open the WAYPOINT page.
2. R7 (3007) to copy to the next free mission slot. The CDU now shows the new slot.
3. Elevation digits, then L5 (3002).
4. Latitude, then L7 (3003).
5. Longitude, then L9 (3004).
6. Name, then R3 (3005). Use a name that is not already in the database, or the CDU jumps to that point instead of renaming.

**Lat/long typing format: not stated exactly in the manual.** It only says "degrees, minutes and thousandths of a minute" (p287). The display format shown elsewhere is `N31 17.186 W086 07.074` (TAD, p365). The usual way to type it on the CDU is hemisphere letter + digits with no spaces and no decimal point, e.g. `N3117186` and `W08607074`. Check this in the cockpit before relying on it.

Two more things to check in the cockpit:
- Whether elevation needs to be entered before or after lat/long. If DTSAS coordinate ranging (CR) is on, entering a position may fill in the elevation by itself (p286).
- What R7 does when all mission slots are full.

### (2) Flight plans (FPM), lower priority now

FPMENU page (FPM key, 3013), p299-301:

| Key | Command id | Function |
|---|---|---|
| L3 / L5 / L7 | 3001 / 3002 / 3003 | Activate the flight plan on that row. Pressing it again on the active plan toggles MAN/AUTO sequencing. The active plan gets a `*` (p299-300). It only steers with the AAP STEER PT knob on FLT PLAN (p300). |
| R3 / R5 / R7 | 3005 / 3006 / 3007 | Open FPBUILD for the plan on that row (p300) |
| L9 | 3004 | NEW FP: type a name in the scratchpad, press L9, and FPBUILD opens for the new plan. With an empty scratchpad it gives an input error; when 20 plans exist it shows FULL (p300-301, p564-565). |
| PG UP / PG DN | 3062 / 3063 | More plans, three per page (p564) |

FPBUILD page (p301-302, p566-568):
- L3: name of the plan; L4: plan number shown as "F" + number. R3 (3005) is INSERT mode, for putting points between existing ones (p302).
- L5 / L7 / L9 (3002 / 3003 / 3004) are the point lines. To add a point: type its waypoint **number** and press the left key of the next empty (NEXT) line. After three points, page down with PG DN (3063) (p302, p566).
- To remove a point: page to it, press its left key (its number goes into the scratchpad), then press CLR (3058). This only takes it out of the plan; the waypoint itself is kept (p567-568).
- The manual describes no way to delete a whole flight plan. To clear one, remove its points one at a time.

## Mark points and naming

### (1) A-10C II mark points

From the A-10C II flight manual.

- Markpoints are letters A to Y, 25 in all. When all 25 are in use, the next mark overwrites Mark A and carries on in order from there. Z is kept for the weapon release mark (p202, p562-563).
- A mark can only be **created** three ways (p562-563):
  - Overhead: the CDU MK key (3055) or the UFC MK button marks the aircraft's own position (p207, p303).
  - Designated: TMS right short marks the point under the HUD TDC, TGP, Maverick or TAD cursor (p434, p562).
  - Weapon event: a weapon release makes mark Z.
- The manual gives no way to create a mark from typed lat/long. To place a mark at a typed position, you would make one first (MK at your own position) and then overwrite it on the WAYPOINT page:
  1. Type its letter and press L3 (3001) to show it.
  2. Overwrite the latitude with L7 (3003) and the longitude with L9 (3004).
  3. Rename it with R3 (3005), which works for marks A to Z (p285-286).

  Whether L7 and L9 accept new coordinates on a mark is not stated, so check it in the cockpit.
- A mark can be copied into the mission waypoint list with the WAYPOINT page copy key, R7 (p202, p287).
- After a mark is made, the CDU jumps to the WAYPOINT page for it, unless mark Z is on screen (p202).

**For the loader:** adding points as new **mission waypoints** (WAYPOINT page, R7 copy, then elevation, lat, long and name, as described above) fits the manual better than using marks. Marks are limited to 25, wrap round onto A, and cannot be made from coordinates directly.

### (2) A-10C II waypoint name limit

- Up to **12 alphanumeric characters**, entered with R3 on the WAYPOINT page (p278 for the steerpoint page, p285 for the waypoint page).
- The manual does not list the allowed characters beyond "alphanumeric". The CDU keyboard has A-Z, 0-9, `.`, `/` and space (SPC); see the key table above.
- If the name has two or more characters and starts with a letter, R3 is read as a database search. If that name already exists, the CDU jumps to that point instead of renaming the shown one (p285-286).
- Safe rule for the loader: A-Z and 0-9 only, start with a letter, at most 12 characters, unique (for example `FT01` and up).

### (3) CH-47F names (CH-47F Early Access Guide)

Source: `Mods\aircraft\CH-47F\Doc\DCS CH-47F Early Access Guide EN.pdf`, read with `pdftotext -layout`. Page numbers are the guide's printed numbers.

- ACP name (IDENT): "a slash ... followed by up to nine characters", entered with LSK L2 on the ACP List page (p98; also p101 and p145). So the limit is **9 characters**, typed as `/NAME`. The guide does not list the allowed characters. The CH-47F CDU's alphanumeric keys are A-Z and 0-9, with `.`, `/` and `-`. Our loader's A-Z/0-9, 9-character rule fits this.
- ACPs are 1 to 89; 90 to 99 are the Marks (p98-99).
- FPLN page, adding points (p108-109):
  - Item 4 says to type "coordinates, a slash and the name of an ACP, or the name of an aeronautical point", then press the key next to END (L2 to L5).
  - Read with p106, that is a list of three choices: lat/long, `/ACPNAME` for a stored ACP, or a DAFIF name.
  - It does **not** describe giving a name to a point typed by lat/long on the FPLN page.
  - This matches our cockpit test: typing `/NAME` together with a position was refused (commit 4095002).
  - To get a named point in a route, store it as a named ACP first (ACP List: position on L1, `/NAME` on L2), then add it to the flight plan as `/NAME`.
- Lat/long format on FPLN: degrees, minutes and decimal minutes as one string with no spaces.
  - At least 4 digits for each field. The leading zero of the E/W degrees can be left out, and so can trailing zeros after the decimal point (p108).
  - Our current format, `N3133.247E06550.767`, fits this.

## CH-47F ACP LIST flow (CH-47F Early Access Guide)

Source: `Mods\aircraft\CH-47F\Doc\DCS CH-47F Early Access Guide EN.pdf`, printed page numbers. The example scratchpad strings in the guide are pictures, so the text extraction does not show them.

### The ACP LIST page (p97-99)

- Path: IDX key, then PROC/PATT (LSK L6), then ACP LIST (LSK L6) (p97, p100).
- ACPs are 1 to 89; Marks are 90 to 99. Marks are made with the MARK key at your present position (p69, p99).

| Key | Function |
|---|---|
| L1 | ACP POSN. With coordinates in the scratchpad, it sets the position. With an index number in the scratchpad ("3", "07", "15"), it **recalls that ACP** (p98). |
| L2 | IDENT: `/` followed by up to 9 characters (p98) |
| L3 | ELEV in feet (p98) |
| R2 | DATUM (not implemented) |
| L6 on this page | "Select ACP": marks ACPs for copying or importing into the FPLN/ALTN plans (p98). Copy ACP is not implemented. |

When a position is entered, the datum defaults to 47 (WGS-84) and the elevation to 0 ft MSL (p100, note). So elevation has to be entered **after** the position.

### Adding a new ACP (p100-101, repeated on p145)

1. IDX, then L6, then L6.
2. Use the scroll/paging keys (up/down) to **scroll to an empty ACP index**.
3. Type the position (lat/long in degrees and decimal minutes, no spaces), then L1.
4. Type `/NAME`, then L2.
5. Type the elevation, then L3.

Editing an existing ACP (p101, p145) is the same, except that you can reach it either by scrolling or by typing its index number and pressing L1.

### Is there a save or store key?

- The guide documents no save or store key, or store LSK, for ACPs. Each L1, L2 or L3 press writes that field straight away (p98, p101).
- The PAD key "saves the contents of the on-screen scratchpad to memory and then clears the scratchpad" (p69). That is a scratchpad memory, not an ACP store.
- SAVE FPLN on the FPLN MGMT page saves the flight plan to the data cartridge and is not implemented (p105).
- **"MUST SAVE ACP FIRST" (or anything like it) does not appear anywhere in the guide.** Its meaning is undocumented. My best guess: the CDU wants a slot to hold a stored position (L1 with coordinates) before it takes another field, or before it lets you move on.

### Our current steps compared with the guide

Our steps: CLR, CLR, IDX, L6, L6, then for each point: slot number + L1, lat/long + L1, `/NAME` + L2, elevation + L3.

| Step | Matches the guide? |
|---|---|
| CLR, CLR, IDX, L6, L6 | Yes (p100) |
| **slot number + L1** | **Most likely the wrong step.** The guide only uses "index + L1" to *recall an existing ACP for editing* (p98, p101, p145). For a new ACP it says to *scroll* to an empty index (p100, p145). On an empty slot, index + L1 may be refused, or may give the "save ACP first" message. Fix to try: scroll with the arrow keys from the ACP the page opens on, and count empty slots. Alternatively, enter the position first on whatever slot is shown, if it is empty. |
| lat/long + L1 | Yes (p100). Must come before IDENT and ELEV, because entering a position resets ELEV to 0. |
| `/NAME` + L2 | Yes (p98, p101): slash plus up to 9 characters |
| elevation + L3 | Yes (p101). Correct to do it last. |

The order position, then name, then elevation is right. The doubtful part is how we get to an empty slot.

### FPLN: adding a stored ACP by name

- p108 lists the ways to add a point on the FPLN page: a DAFIF ID; **"a slash (/) followed by the ID of the ACP"** (example ACP01 "MUSTANG"); MGRS (not implemented); or lat/long. Then press the line key next to END (L2 for the first point, L2-L5 after that, scrolling with the arrow keys) (p108-109).
- So typing `/NAME` next to END adds a stored ACP. This is confirmed as a documented entry method. It depends on the ACP having been stored under that IDENT first.
- Another documented way: select ACPs with L6 on the ACP LIST page, then press the line key at the place you want in the FPLN page sequence (p98-99).
- The guide does not describe naming a point typed by lat/long on the FPLN page (p108-109). Creating a new flight plan needs the old one erased first (p108).

## A-10C II: can mission waypoints be deleted?

**No.** The CDU has no way to delete a mission waypoint.

### Flight manual (`DCS A-10C II Flight Manual EN.pdf`)

I searched the whole manual for delete, remove, erase and overwrite:
- There is no delete function for mission waypoints on the WP MENU page (p276-277) or the WAYPOINT page (p285-287).
- The only removal described is taking a point **out of a flight plan** (p567-568). On FPBUILD, press the left key next to the point; its number goes into the scratchpad. Then press CLR. The manual says this "does not delete the waypoint, but only removes it from the flight plan."
- Markpoints are never deleted either: after 25, the next mark overwrites A (p202).

### Forum

- ED forum 370121, "Deleting Waypoints etc. A10 II" (March 2025, read in the browser): "No you can't delete way points." The real-aircraft way of working is to start the flight with placeholder mission waypoints and **overwrite** them: a block of slots for targets, another for IPs, and so on. You can overwrite either:
  - by changing the coordinates on the WAYPOINT page; or
  - with the copy key (the "?*" target-symbol key, R7 = 3007) after typing a **waypoint number** in the scratchpad. That copies the shown point (for example a fresh markpoint) into that number, overwriting it.
- In the same thread a player says a markpoint delete button exists in the real jet, but it does nothing in DCS. Our `clickabledata.lua` gives the blank V1/V2 keys (3053/3054) as "No function", which agrees.

### What this means for the loader

- Every Route in the Hog fills the next free mission slots. They are not reused within that flight.
- A new mission or respawn starts again from the mission editor's waypoints.
- An option worth testing: "overwrite slots N to M". For each point, type the slot number, press L3 to show that waypoint, then type over latitude (L7), longitude (L9), elevation (L5) and name (R3). That is the edit method documented on p285-287, and it reuses slots instead of filling new ones. Needs a cockpit test.

Sources: flight manual p202, p276-287, p567-568. Forum: https://forum.dcs.world/topic/370121-deleting-waypoints-etc-a10-ii (also https://forum.dcs.world/topic/286982-delete-mark-points from a search snippet only, about the markpoint delete button).
