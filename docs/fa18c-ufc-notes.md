# F/A-18C Hornet: UFC / AMPCD notes for the waypoint loader

Researched 2026-12-02 (read-only). Sources:
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\FA-18C\entry.lua`
- `...\FA-18C\Cockpit\Scripts\devices.lua`, `command_defs.lua`, `clickabledata.lua`, `clickable_defs.lua`
- `...\FA-18C\Doc\DCS FA-18C Early Access Guide EN.pdf` (pdftotext; page numbers are the guide's printed numbers)
- the open-source **DCS Waypoint Editor** (Santi871), `src/drivers.py`, class `HornetDriver`: https://github.com/Santi871/DCSWaypointEditor. This is a working tool that types Hornet waypoints. It is not official, but it was used by many players.
- forum/wiki search snippets: Hoggit F/A-18C wiki; ED forum 183884 "how to enter coordinates for Waypoints?"; ED forum 195405 "JTAC Coordinates in Lat/Long for the F/A-18C"

## Unit type

`entry.lua`: `make_flyable('FA-18C_hornet', ...)`. The type is **`FA-18C_hornet`**. Single seat.

## Devices (devices.lua, counted)

| Device | id |
|---|---|
| UFC | **25** |
| IFEI | 33 |
| MDI_LEFT (left DDI) | 35 |
| MDI_RIGHT (right DDI) | 36 |
| AMPCD (centre colour display, usually showing the HSI) | **37** |

## Command ids

`command_defs.lua` resets `count = start_command` (3000) before each table, and each `counter()` adds 1. Every key below is a plain `short_way_button` (`button_prototype`, `arg_value {1}`). **Press with 1 and release with 0.** There are no −1 keys on the UFC.

### UFC (device 25)

| Key | Name | id |
|---|---|---|
| A/P, IFF, TCN, ILS, D/L, BCN, ON/OFF | FuncSwAP..FuncSwOnOff | 3001-3007 |
| COMM1 / COMM2 channel (pull) | Comm1Fcn / Comm2Fcn | 3008 / 3009 |
| **Option select 1-5** (the five windows beside the scratchpad) | OptSw1..OptSw5 | **3010-3014** |
| I/P | SwIP | 3015 |
| ADF | SwADF | 3016 |
| EMCON | SwEMCON | 3017 |
| **0** | KbdSw0 | **3018** |
| **1-9** | KbdSw1..KbdSw9 | **3019-3027** (digit d = 3018 + d) |
| **CLR** | KbdSwCLR | **3028** |
| **ENT** | KbdSwENT | **3029** |

Hemisphere keys during lat/long entry: **2 = N, 8 = S, 6 = E, 4 = W**. This is from the Waypoint Editor code and matches the forum posts.

### AMPCD pushbuttons (device 37)

`command_defs.lua` says: "Pushbuttons are numbered clockwise from the lowest button at the left side". The rule is `count = start_command + 10`, then PB1..PB20 = counter(). So **AMPCD PB n = 3010 + n** (PB1 = 3011 … PB20 = 3030). The same ids are used on the left and right DDIs (`MDI_PB_n`), but on their own device ids (35/36).

Clockwise from the lowest-left button:
- PB1-5: left side, bottom to top
- PB6-10: top, left to right
- PB11-15: right side, top to bottom
- PB16-20: bottom, right to left

## Waypoint pages (guide p119, p123-141)

- HSI > **DATA** > **WYPT** sublevel (p139-141).
- **PB12 / PB13** step the selected waypoint up and down (p126, p141).
- **PB5** = "UFC". It puts POSN, ELEV, GRID and O/S in the UFC option windows (p126). The GRID section on p135 says "the pushbutton labeled UFC (PB20)" instead. The Waypoint Editor presses AMPCD **5**, so 5 is the one in practice.
- **PB1** = WP SEQUFC: insert or delete waypoints in the sequence (p133-134).
- **PB2** = A/A WP (bullseye) (p141, p158).
- Waypoints are numbered **0-59**. Waypoint **59** is put at the mission's bullseye automatically (p158). There are **three sequences** (SEQ 1-3, p119). The mission editor route fills 0..N.

## Lat/long entry and PRECISE

From guide p140-141:
- On HSI DATA > A/C, the **LAT/LONG** option toggles between **DCML** (degrees, minutes, decimals) and **SEC** (degrees, minutes, seconds), "throughout the cockpit".
- **PRECISE** (on HSI DATA > WYPT):
  - **off**: DCML = degrees/minutes/**hundredths**; SEC = degrees/minutes/seconds;
  - **on**: DCML = degrees/minutes/**ten-thousandths**; SEC = degrees/minutes/seconds/hundredths.
- The guide doesn't give the PRECISE pushbutton number in the text. It's a label on Figure 65, which pdftotext can't place, and the Waypoint Editor never presses it for waypoints. **Not confirmed yet.** Read it off the WYPT page in the cockpit (the guide lists it as the "Precise Coordinate Mode" option).

**How the digits are typed.** The forum and Waypoint Editor agree:
- The UFC takes each coordinate in **two parts**: hemisphere key, then **degrees + minutes** (DDMM for lat, DDDMM for lon), **ENT**, then the **decimal part**, **ENT**.
- The decimal point itself is never typed.
- The Waypoint Editor uses this two-part entry for waypoints with 4 decimals (`4530.1234` is typed as `4530` ENT `1234` ENT), in DCML mode, **without** touching PRECISE.
- One forum post says that with PRECISE off "all six digits at once", and in precise mode "the first four, ENTER, then the next four". This needs a cockpit test (see below).

**Do we need PRECISE on?** Our F10 grabs are full-precision decimal degrees, so we can type any number of decimals.
- **PRECISE on + DCML** gives 0.0001' (about 0.2 m), which is the "exact" match for our data.
- **PRECISE off** keeps 0.01' (about 18 m). That's plenty for navigation.

The loader can work either way, but it must **know** which mode it is in, because the number of decimal digits the UFC expects changes. Suggestion:
- Make sure **DCML** is selected (A/C sublevel).
- Leave PRECISE as the jet starts (off), and type DDMM ENT + **2 decimals** ENT.
- Or toggle PRECISE on once and type 4 decimals.

The first cockpit test should check which input the UFC accepts with PRECISE off: 2 decimals, 4 decimals, or the decimals in the same entry.

## Keystroke sequence for one waypoint

This follows the Waypoint Editor's working sequence. Command ids are shown in brackets.

Setup, once, with the HSI on the AMPCD:
1. AMPCD **PB10** (3020): DATA
2. AMPCD **PB19** (3029): WYPT sublevel, as the Waypoint Editor uses it
3. UFC **CLR** ×2 (3028)

For each waypoint:
4. AMPCD **PB12** (3022): next waypoint number. **PB13** (3023) goes back. The Editor writes from the current waypoint + 1 onward, one PB12 per point.
5. AMPCD **PB5** (3015): UFC options (POSN / ELEV / GRID / O/S)
6. UFC **OptSw1** (3010): **POSN**
7. Latitude: **2** (N) or **8** (S), then **DDMM**, **ENT** (3029), then the decimals, **ENT**
8. (Pause about 0.5 s; the Editor waits here.)
9. Longitude: **6** (E) or **4** (W), then **DDDMM**, **ENT**, then the decimals, **ENT**
10. Elevation: UFC **OptSw3** (3012) for **ELEV**, then **OptSw1** (3010) for **FEET**, then the digits, **ENT**
11. UFC **CLR** (3028)

At the end: UFC CLR ×3, AMPCD PB19, AMPCD PB10 (back to the HSI).

With **PRECISE on**, the Waypoint Editor's PP-mission code shows the elevation as ELEV pressed twice (OptSw4 ×2) in **metres**. That's the PP page, not the WYPT page. For the WYPT page, use the ELEV / FEET order above.

**Timing used by the Waypoint Editor:** 0.2 s press and 0.2 s after for every key, and 0.5 s release on the hemisphere key and each ENT. That's much slower than ours; start near it and speed up after testing, as we did with the F-16.

## Adding to the route sequence (optional)

Steps 4-11 write the **positions** of waypoints. To have them **joined in a sequence** (the lines on the HSI), from WYPT: **PB1** (WP SEQUFC), then UFC **INS**, then the waypoint number, **ENT**. This adds it to the end of the selected sequence; each waypoint can only be in a sequence once (p133-134). The Editor uses `AMPCD PB15` ×2 to change sequence, then `PB1`, then for each point `OptSw4` + number + ENT.

## Open points for the first cockpit test

1. Which pushbutton is **PRECISE**, and is it boxed in a cold or hot start?
2. With PRECISE off: does `DDMM ENT mm ENT` (2 decimals) work, or does the UFC want all digits in one entry?
3. Does **PB19** open WYPT as the Editor assumes? The guide's figure puts WYPT on the DATA page's top row, so it could be a different PB in this version.
4. Where should the loader start writing? Waypoint 1 overwrites the mission route. A start number chosen by the player, or "after the last used waypoint", would be safer, and must never reach 59 (bullseye).

## Update: button labels from the cockpit's own display files (answers the open points)

Source: `Mods\aircraft\FA-18C\Cockpit\Scripts\Multipurpose_Display_Group\Common\indicator\Pages\MPD\HSI\*.lua`. These are the pages the AMPCD/DDI actually draw. `add_PB_label(n, ...)` puts the label next to pushbutton n, numbered the same way as the AMPCD PB commands (3010 + n).

**HSI main page** (`HSI_MAIN.lua`): PB2 VEC, PB3 MODE, PB4 ILS, PB5 TCN, PB7 UPDT, **PB10 DATA**, PB11 WYPT (waypoint steering), PB14 WPDSG, PB15 SEQ#, PB16 AUTO, PB17 TIMEUFC, PB19 STD HDG, PB20 SENSORS.

**DATA pages, top row** (the same on A/C, WYPT, TCN and GPS): PB6 **A/C**, PB7 **WYPT**, PB8 TCN, PB9 MDATA, PB10 **HSI** (back to the HSI). PB11 NAVCK.

**DATA > WYPT page** (`HSI_DATA_WYPT.lua`):
- PB1 SEQUFC
- PB2 A/A WP
- PB3 GPS
- PB4 SLEW
- **PB5 UFC**
- **PB12 ▲ / PB13 ▼** (step the waypoint up and down)
- PB14 REF WP
- PB15 sequence
- PB16 FLRP
- PB17 OVFLY
- **PB19 PRECISE**: boxed when on. The box comes from cockpit parameter `MPD_HSI_WYPT_isPrecise`.
- PB20 DATUM 47 / WGS-84

**DATA > A/C page** (`HSI_DATA_AC.lua`): **PB15 LATLN**, which toggles DCML/SEC. The cockpit parameter is `MPD_HSI_DATA_AC_isLATLN_DCML`. Also PB5 UFC, PB13 HDG, PB17 TAWS.

So:
1. **PRECISE = AMPCD PB19 (3029) on the WYPT page.** It is a toggle.
2. **WYPT page = PB7 (3017)** on any DATA page. Pressing DATA (PB10 on the HSI) opens the DATA pages on whichever sub-page was last used, so **always press PB7 after DATA**. The Waypoint Editor's "PB19 after DATA" was really toggling PRECISE.
3. The loader doesn't have to guess the modes. In the export environment, `list_cockpit_params()` returns the current values of the cockpit parameters (names above), so the loader can read `MPD_HSI_WYPT_isPrecise` and `MPD_HSI_DATA_AC_isLATLN_DCML` and press PB19 (on WYPT) or PB15 (on A/C) only if needed. **Check in the cockpit** that those two parameters show up in `list_cockpit_params()` with 0/1 values. If they don't, fall back to "press PB19 once and look": the user can see the box.

**Updated flow for one waypoint** (AMPCD = device 37):
1. AMPCD **PB10** (3020): DATA. **PB6** (3016): A/C. Make sure LATLN is DCML (PB15 = 3025 if it isn't).
2. **PB7** (3017): WYPT. Make sure PRECISE is in the wanted state (PB19 = 3029 if it isn't).
3. For each point:
   1. step to the waypoint with PB12/PB13 (3022/3023). The user's rule is to start at 0 and go up, never reaching 59.
   2. **PB5** (3015): UFC
   3. UFC OptSw1 (3010): POSN
   4. latitude: 2/8, DDMM, ENT, decimals, ENT. That's 2 decimals with PRECISE off and 4 with it on.
   5. longitude: 6/4, DDDMM, ENT, decimals, ENT
   6. elevation: OptSw3 (ELEV), OptSw1 (FEET), the digits, ENT
   7. CLR
4. **PB10** (3020): back to the HSI.
