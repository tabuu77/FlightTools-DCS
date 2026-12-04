# OH-58D Kiowa waypoint auto-entry notes

Read-only research on the user's PC, 2026-12-03 (module files, OH58D_User_Guide.pdf, TheWay 2.5.0). Nothing cockpit-tested yet.

## 1. Unit type and seat
- Type string: `OH58D` (`make_flyable('OH58D', …)` in entry.lua; TheWay matches the same). Folder is `Mods\aircraft\OH-58D` (hyphen).
- No readable seat status: no `get_param_handle` calls or seat parameter in the cockpit Lua. Device 15 (COMMON) has 3001 = occupy pilot seat, 3002 = occupy copilot seat (they move the player, don't report).
- Manual p.23: solo, either seat has access to all inputs. With a second player, inputs are limited to your own seat. TheWay asks the user / saved preference.
- Pilot = right seat, copilot = left seat.

## 2. Device and command ids (press 1, release 0, same id)
| Device | Id |
|---|---|
| Right MFD (pilot) `RMFD` | 11 |
| Left MFD (copilot) `LMFD` | 23 |
| Keyboard `MFK` (shared) | 14 |

MFD bezel (same on 11 and 23): L1-L5 3001-3005, R1-R5 3013-3017, B1 VSD 3008, B2 HSD 3009, B3 MMS 3010, B4 COMM 3011, INIT 3019. Right MFD aux-panel INIT 3018.

Keyboard device 14 (binding ids from inputTables.lua; click ids from clickabledata.lua). TheWay uses binding ids.
| Key | Binding | Click |
|---|---|---|
| 1-9 | 3053-3061 | 3006-3014 |
| 0 | 3062 | 3015 |
| A-Z | 3063-3088 | 3025-3050 |
| ENTER | 3089 | 3023 |
| Decimal | 3090 | 3016 |
| CLR | 3091 | 3017 |
| Left arrow (backspace) | 3092 | 3051 |
| Right arrow (space) | 3093 | 3052 |
| Space | 3094 | 3021 |
| Minus | 3095 | 3024 |
| IFF/TUNE/SCAN/IDNT | 3018/3019/3020/3022 | same |

Real devices: 11, 23, 14 (`avMFDDevice`, `avMFKDevice`). Avoid `PILOT_WRAPPER` (19) / `COPILOT_WRAPPER` (20) (head/visor) and `SYNC_*` (multicrew sync).
Left MFD INIT toggles L2MUM mode; sequence likely fails there. Right MFD safer solo.

## 3. Manual steps (printed page numbers; PDF page = +2)
Create (p.194): B2 (HSD) > R2 (NAV SETUP) > L4 (NEW WPT); cursor in L1. Enter ID; position in L2 (UTM) or L2 lat / L3 long; elevation L4; R5 STORE. ENTER confirms typed data (p.56). Page then offers next free slot.
Edit (p.195): same, type existing ID, its data loads, overwrite, STORE.
Delete (p.196-197): B2 > R2 > L5 (WPT LIST) > R1 (DEL WPT) > number or `ALL`. Fails if used in a route/battlefield graphic (key flashes `RTE #` / `BF ##`); mission waypoints load as default route, so overwrite instead.

| Item | Format |
|---|---|
| ID / name | `#W`, `##W`, `#ABCDE`, `##ABCD`; 6 chars max (p.194) |
| Max waypoints | 99 (p.106) |
| UTM | `37T-GG-1369-1046`, 4+4 digits, 10 m (p.106) |
| Lat/long | `N35°58.23'`, `E036°46.64'`; 2 decimals, 3-digit long, hemisphere first (p.76) |
| Elevation | M on UTM page (p.107), F on lat/long NAV Align (p.76) |
| UTM/LL toggle | R4 on New Waypoint page (p.107) |
Unknown: exact lat/long keystrokes, elevation limits.

Active waypoint (p.96): HSD L2 next, L3 previous, R3 cycles 3 routes. Direct-to (p.203): HSD L1 (DIR POINT), L1, type ID, R5 STORE. Add to route (p.203): B2 > R2 > L1/L2/L3 (route 1/2/3) > L1 ADD LEG > ID. Points outside a route/graphic show only in the list, not HSD/map (p.237).
Targets (p.200-202): B2 > R2 > R4 NEW TGT, L2 position, elevation, R5; IDs `#T`/`##T`. Target list NAV SETUP R5, delete R1 (p.103, 110).
Clear a route (p.105): Route Setup > R4 DEL LEG > `ALL` > ENTER.
Alternative: saved missions `Saved Games\DCS_OH58D\MissionN.json`, slots 1-3 (p.192-193), not inspected.

## 4. TheWay 2.5.0 (`%LOCALAPPDATA%\Programs\theway`) supports the Kiowa
MFD = 11 right seat, 23 left.
1. B2 (3009), R2 (3014), L4 (3004)
2. Per waypoint: L2 (3002), CLR (3091), type UTM without spaces e.g. `37TGG13691046`, ENTER (3089); L4 (3004), CLR, elevation, ENTER; R5 (3017) store.
3. B1 (3008) to leave.
Delay: fixed 200 (likely ms) per press with value 1 + release; slider has no effect. DCS-side split not read.
Caveats: never sets the ID (uses offered slot); assumes UTM mode; types elevation in feet though the UTM page shows metres (~3.3x too high).

## Cockpit tests first
1. One waypoint in UTM on the right MFD, elevation in metres.
2. Type `100` in UTM mode; check it stores as `100M`.
3. Check whether the page always opens in UTM; if not, need to read the display before R4.
Recommendation: build on UTM (known typing format, more precise than 2-decimal lat/long).
