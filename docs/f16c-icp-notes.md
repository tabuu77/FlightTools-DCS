# F-16C Viper: ICP and DED notes for the waypoint loader

Read from the local DCS install on 2026-12-02 (nothing was changed). Sources:
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\F-16C\entry.lua`
- `...\F-16C\Cockpit\Scripts\devices.lua`, `command_defs.lua`, `clickabledata.lua`, `clickable_defs.lua`
- `...\F-16C\Doc\DCS F-16C Early Access Guide EN.pdf`, read with `pdftotext -layout`. Page numbers are the guide's printed numbers.

## (1) Unit type

- `entry.lua`: `make_flyable('F-16C_50', ...)`. So the player unit type is **`F-16C_50`**. As a Lua pattern: `"F%-16C_50"`.
- Single seat, so there is no seat switch.

## (2) ICP device and command ids

- **Device:** `devices["UFC"]` = **17** (Upfront Controls with the Integrated Control Panel, `devices.lua` line 27). The DED is driven through this device too.
- **Command ids:** `command_defs.lua` sets `count = start_command` (3000) just before `ufc_commands`, and every `counter()` adds 1. So the ids are 3000 + position in the list.
- **How to press:** every ICP key below is a plain button: `arg_value {1}`, `arg_lim {0,1}` (`button_prototype` in `clickable_defs.lua`). Press with `GetDevice(17):performClickableAction(cmd, 1)` and release with `0`.
- **The DCS ("dobber") switch** is a spring-loaded switch with a **separate command for each direction**: `springloaded_2_pos_tumb_small`, `arg_value {1,1}`. So UP, DOWN, RTN and SEQ are each pressed with `1` and released with `0`. **No âˆ’1 is needed.**

| Key | Name in `command_defs.lua` | Command id | Alternate meaning |
|---|---|---|---|
| UFC power switch | UFC_Sw | 3001 | |
| 0 | DIG0_M_SEL | 3002 | M-SEL; `-` sign in some fields |
| 1 | DIG1_T_ILS | 3003 | T-ILS. On the LIST page: DEST. |
| 2 | DIG2_ALOW | 3004 | **N** (north) in a LAT field |
| 3 | DIG3 | 3005 | |
| 4 | DIG4_STPT | 3006 | **STPT** page from CNI; **W** (west) in a LON field |
| 5 | DIG5_CRUS | 3007 | CRUS |
| 6 | DIG6_TIME | 3008 | **E** (east) in a LON field |
| 7 | DIG7_MARK | 3009 | MARK |
| 8 | DIG8_FIX | 3010 | **S** (south) in a LAT field |
| 9 | DIG9_A_CAL | 3011 | A-CAL |
| COM1 | COM1 | 3012 | |
| COM2 | COM2 | 3013 | |
| IFF | IFF | 3014 | |
| LIST | LIST | 3015 | LIST page |
| ENTR | ENTR | 3016 | Accept |
| RCL | RCL | 3017 | Reject; clears what was typed |
| A-A | AA | 3018 | Master mode (avoid) |
| A-G | AG | 3019 | Master mode (avoid) |
| (knobs) | RET_DEPR, CONT, SYM, BRT | 3020-3023 | |
| (FLIR) | Wx, FLIR_INC, FLIR_DEC, FLIR_GAIN_Sw | 3024-3027 | |
| (switch) | DRIFT_CUTOUT, WARN_RESET | 3028-3029 | |
| DED increment (up) | DED_INC | 3030 | Next steerpoint number on STPT/DEST |
| DED decrement (down) | DED_DEC | 3031 | Previous steerpoint number |
| Dobber **RTN** | DCS_RTN | 3032 | Back to the CNI page. **Press with −1.** |
| Dobber **SEQ** | DCS_SEQ | 3033 | Next sub-page (e.g. UTM DEST â†’ DEST DIR) |
| Dobber **UP** | DCS_UP | 3034 | Asterisks to the previous field |
| Dobber **DOWN** | DCS_DOWN | 3035 | Asterisks to the next field. **Press with −1.** |
| F-ACK | F_ACK | 3036 | |
| IFF IDENT | IFF_IDENT | 3037 | |

## (3) Typing steerpoint N's lat, long and elevation

The guide gives two pages for this:
- **STPT page** (ICP 4 from CNI, p207): it only edits the **currently selected** steerpoint. Typing a new number there also changes which steerpoint you are steering to.
- **DEST DIR page** (LIST, then 1, then SEQ, p209-213): edits **any** steerpoint and leaves the selected one alone (p207, p212).

**For the loader, use DEST DIR.**

Steps from the guide, "Editing a Steerpoint" (p212-213), with command ids:

| Step | Keys (ids) |
|---|---|
| 0. Start from CNI | Dobber RTN (3032) |
| 1. LIST page | LIST (3015) |
| 2. DEST pages (the first one is UTM DEST) | 1 (3003) |
| 3. DEST DIR page (P2) | Dobber SEQ (3033) |
| 4. Steerpoint number | digits of N, then ENTR (3016). RCL rejects. |
| 5. Asterisks to LAT | Dobber DOWN (3035) |
| 6. Latitude | 2 for N or 8 for S, then **`DDMMMMM`**: 7 digits, degrees and minutes to 3 decimals, no dot. N 41Â°12.345' = `2` `4112345`. Then ENTR. |
| 7. Asterisks to LON | Dobber DOWN (3035) |
| 8. Longitude | 6 for E or 4 for W, then **`DDDMMMMM`**: 8 digits with the leading zero. E 041Â°12.345' = `6` `04112345`. Then ENTR. |
| 9. Asterisks to ELEV | Dobber DOWN (3035) |
| 10. Elevation | **feet MSL**, digits, then ENTR (p207 item 4, p213) |
| 11. Next point | Dobber UP back to the steerpoint field, then type the next number and ENTR. Or use DED INC (3030). |
| 12. Back to CNI when done | Dobber RTN (3032) |

- The STPT page uses the same formats: latitude `DDMMMMM`, longitude `DDDMMMMM`, elevation in feet (p207).
- **Check in the cockpit:**
  - Whether the asterisks move to the next field by themselves after ENTR. The guide says to press DOWN each time; if they do move by themselves, an extra DOWN would skip a field.
  - Whether a newly selected steerpoint number puts the asterisks back on the number field. When an MGRS conversion finishes, they do go back there automatically (p208).
- **No names.** The F-16 steerpoint has no name or IDENT field: only the number, lat, long, elevation and TOS (p205, p207). So the name box does not apply in the Viper.

## (4) Steerpoint numbers

From p204-205, p207-208 and p220:

| Numbers | What they are |
|---|---|
| **1-25** | **Navigation** steerpoints. Only these can be in the 3 navigation routes. They are shown on the HSD and HAD (circle = STPT, square = IP, triangle = TGT). |
| 1-20 | The only ones with AUTO sequencing (p208, p226) |
| 21-25 | Can also be typed as MGRS (UTM DEST page) and converted (p205, p207-209) |
| **26-30** | **Markpoints**, made with MARK. They are stored in order, and after 30 they wrap round to 26 (p220). |
| Others | The other partitions: geographic lines, pre-planned threats, datalink, destinations, extended datalink (p204). The guide gives no numbers for them in the part I read. Bullseye has its own BULL page (p356-357). |

**For the loader:** write to steerpoints **1-25** only. That is a maximum of 25 points, or 20 if you want AUTO sequencing all the way.

The mission editor's route fills 1-N, so an option such as "start at steerpoint N" (like the Chinook's old start slot) would stop it overwriting the mission's own route. Make that the player's choice.

Not checked: whether a steerpoint written by DEST DIR joins the active route. Routes come from the DTC/mission editor (p226), so a new point in 1-25 probably shows on the HSD as a steerpoint but may not be in the route sequence. Check this in the cockpit.
