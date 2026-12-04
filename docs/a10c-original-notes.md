# Original A-10C (ED): compared with the A-10C II

Read from the local DCS install on 2026-12-02, right after the user installed the original A-10C. Nothing was changed.

Files:
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\A-10C\entry.lua` and `Cockpit\Scripts\{devices,clickabledata,command_defs}.lua`
- the same files under `...\A-10C_2\` for comparison

## Unit type

- `entry.lua`: `make_flyable('A-10C', ...)`, `type = "A-10C"`. So `LoGetSelfData().Name` and `DCS.getPlayerUnitType()` give **`A-10C`**. The A-10C II gives `A-10C_2`.
- The current loader and overlay check for `t == "A-10C_2"` exactly, so the original A-10C is **not recognised yet**. It needs `t == "A-10C" or t == "A-10C_2"`, in the loader (`aircraft()`) and in the hook (`aircraftKind()`).

## CDU and AAP: the same as the A-10C II

- `devices.lua`: **CDU = device 9, AAP = device 22**, the same as the A-10C II. The only difference in the file is near the end: the A-10C II has an extra `SCORPION_HMCS` device (75), which moves `CREW_ANIMATION` and `VISOR` along by one. That doesn't affect anything we use.
- `command_defs.lua`: `start_command = 3000`, `Button_N = 3000 + N`. Same scheme.
- `clickabledata.lua`: I compared all 72 lines that use `devices.CDU` or `devices.AAP` (whitespace normalised). **They are identical** in both modules. So:
  - LSK 3L/5L/7L/9L = 3001-3004; 3R/5R/7R/9R = 3005-3008
  - SYS 3009, NAV 3010, **WP 3011**, OSET 3012, **FPM 3013**, PREV 3014
  - digits 1-9 = 3015-3023, **0 = 3024**, `.` 3025, `/` 3026, **A-Z = 3027-3052**
  - MK 3055, BCK 3056, SPC 3057, **CLR 3058**, FA 3059, PG UP/DN 3062/3063, BLANK L/R 3064/3065, +/− 3066/3067
  - **AAP CDU Page Select knob:** device 22, Button_4 = **3004**, arg 475, 4 positions, step 0.1. Same definition, so **0.0 = OTHER**, as confirmed in the A-10C II.

## For the loader

Treat `A-10C` exactly like `A-10C_2`: same keys, knob and WAYPOINT page flow, and the same name limit (12). The CDU manual pages are the same as in the A-10C II manual (`docs/a10c2-cdu-notes.md`). Only the unit type check needs widening. A quick cockpit test in the original A-10C would confirm it.
