# C-130J-30 (ED): CNI-MU notes for the waypoint loader

Researched 2026-12-02 (read-only). Sources:
- `C:\Program Files\Eagle Dynamics\DCS World\Mods\aircraft\C130J\entry.lua`
- `...\C130J\Cockpit\Scripts\devices.lua`, `command_defs.lua`, `clickabledata.lua`, `clickable_defs.lua`
- `...\C130J\Cockpit\Scripts\CNI_MU\pages\*.lua` (the CNI page layouts)
- `...\C130J\docs\DCS C-130J User Manual.pdf`, read with pdftotext. Page numbers are the manual's printed "PAGE n".
- TheWay's `app.asar` on this PC

## 1) Unit type

`entry.lua`: `make_flyable('C-130J-30', ...)`, so the type is **`C-130J-30`**. The entry file also lists `type = "C-130J"`, but only `C-130J-30` is made flyable. Match both to be safe: `n:find("^C%-130J")`.

## 2) CNI-MUs (the C-130J's CDUs) and seats

| Device | id (counted) |
|---|---|
| **P_CNI** (pilot, left seat) | **25** |
| **C_CNI** (copilot, right seat) | **26** |
| AC_CNI (augmented crew) | 27 |

The manual (p175) also refers to the pilot's and copilot's CNI scratchpads separately.

**Detecting the seat in Export.lua:** the module has no `SEAT` param that I could find. The generic `GetDevice(0):get_current_seat()` (0 = pilot) is what SRS uses for other multi-seat modules. **Untested for the C-130J.** Until it's confirmed, use a seat setting with the pilot (25) as default, like the Chinook's seat switch.

## 3) Command ids (command_defs.lua)

`reset_to_init()` sets the counter to 3000 before **each** of `P_CNI`, `C_CNI` (and the AC table), so **all three CNIs use the same ids**. Keys are `cni_key_no_stop`: class BTN, `arg_value {1}`, `stop_value {0}`, `use_release_message`. So **press with 1 and release with 0**.

| Key | id |
|---|---|
| LSK **L1-L6** (SELECT_1-6) | **3001-3006** |
| LSK **R1-R6** (SELECT_7-12) | **3007-3012** |
| COMM TUNE | 3013 |
| TOLD | 3014 |
| NAV CTRL | 3015 |
| **INDX** (INDEX) | **3016** |
| MC INDX | 3017 |
| DIR INTC | 3018 |
| **LEGS** | **3019** |
| MARK | 3020 |
| IFF | 3021 |
| NAV TUNE | 3022 |
| MSN | 3023 |
| CAPS | 3024 |
| **EXEC** | **3025** |
| NEXT PAGE | 3026 |
| PREV PAGE | 3027 |
| **DEL** (puts `*DELETE*` in the scratchpad) | **3028** |
| **CLR** (one press = one character; hold over 1 s = all) | **3029** |
| **0-9** | **3030-3039** (digit d = 3030 + d) |
| `.` | 3040 |
| `-` (the +/- key; only minus can be typed) | 3041 |
| **A-Z** | **3042-3067** (letter = 3042 + index) |
| `/` | 3068 |
| space (labelled "Unused") | 3069 |
| BRT up / down | 3070 / 3071 |
| (internal: sync_page, sync_mode, **clear_full_scratch**) | 3072, 3073, **3074** |

`clear_full_scratch` (3074) has no clickable button. It may let a script clear the whole scratchpad in one press; this is untested.

## 4) Building a flight plan from lat/long points

The manual (p260-266, p283-286) says:
- **Route states:** inactive, active and **provisional** (shown as "MOD"). Any change to the **active** route creates a provisional plan, which only takes effect after **EXEC**. The EXEC light stays on until EXEC is pressed (p261).
- **LEGS page:** each line (L1-L5) is a waypoint. You enter waypoints by typing an **identifier** into a LEGS line. L1-L5 with an empty scratchpad copies that line's ident down into the scratchpad. R1-R5 opens WAYPOINT DATA. R6 opens RTE 1 (p265-266).
- **Valid entries** on RTE/LEGS are "waypoint or airport identifiers in the navigation or custom database". If the ident isn't found, "a blank CUSTOM DATA page will be shown where waypoint information can be defined". Once it's defined, the ident can be entered (p262-263).
- **CUSTOM DATA page** (p286, and `CNI_MU\pages\custom_data_detail.lua`):
  - L1 is LAT/LON, shown as `N34°34.16 E036°34.40` (format `%s%02.f^%02.f.%02.f %s%03.f^%02.f.%02.f`). That's degrees and minutes to **2 decimals**, with a 3-digit longitude.
  - L2 is POSITION and L3 is ELEVATION (FT). R6 is the CUSTOM DATA LIST.
  - The CUSTOM DATA LIST is reached from INDX, then R2 (p257, p283).
- So **points can have names** (custom waypoint identifiers). The CNI scratchpad is 14 characters wide (p30). The **identifier length limit isn't stated** in the parts I read. Airway-style idents are usually up to 5 characters, and the LEGS line shows the name with `%s`. **Test** with 5 characters first.
- **Erasing the old flight plan (the Chinook rule: erase first):** on **RTE 1**, putting `*DELETE*` (DEL key) on **L1 (origin)** "while on the ground" **clears the entire flight plan**. It doesn't work in the air (p262). In the air, delete each LEGS line instead: DEL, then L1-L5 for each line, then EXEC.
- L6 on RTE/LEGS shows **ERASE** when a provisional plan exists. That only throws away pending changes (p263, p266).
- **Not stated in the manual:** the **scratchpad format for typing a lat/long** (into CUSTOM DATA L1, or straight into a LEGS line), and the **maximum number of points**. Nothing in the page Lua files shows the input parser either (it's in the C++ CNI device).

### Suggested flow (needs a cockpit test before coding)

Pilot CNI = device 25.
1. Erase (on the ground): LEGS (3019), then R6 (3012) for RTE 1. Press **DEL** (3028), then **L1** (3001). The flight plan is cleared.
2. For each point, create a custom waypoint:
   1. INDX (3016), then R2 (3008) for CUSTOM DATA LIST.
   2. Type the ident (e.g. `WP01` or the player's name), then L1 (3001). A blank CUSTOM DATA page opens.
   3. Type the lat/long, then L1. **The format needs a test.** Try in this order:
      - `N3434.16E03634.40` (a common FMS format, matching the display with the symbols dropped);
      - `N3434.16 E03634.40` (with a space, key 3069);
      - `N343416E0363440`.
      If an entry is wrong, the scratchpad shows INVALID ENTRY (p30).
   4. Type the elevation in feet, then L3 (3003).
3. Build the route: LEGS (3019). Type the ident, then L1 for the first point. For each next one, type the ident and press the line key of the first empty LEGS line (L2, L3 ...; NEXT PAGE 3026 after 5). On RTE 1, the origin at L1 may also need to be set first (the manual says the destination needs an origin). Using the first custom point as the origin is worth trying.
4. If the route is active and shows MOD, press **EXEC** (3025). If it's a new inactive route, RTE 1 R6 **ACTIVATE**, then EXEC (p264).

### What to check in the cockpit first

1. Which lat/long format CUSTOM DATA L1 accepts. Also check whether a lat/long typed straight into a LEGS line is accepted, which would make step 2 unnecessary.
2. The longest custom ident it accepts.
3. Whether DEL + L1 on RTE 1 clears everything (on the ground) and leaves an empty LEGS page.
4. Whether `GetDevice(0):get_current_seat()` returns 0 for the pilot and 1 for the copilot.
5. The maximum number of LEGS / custom points.

## 5) TheWay

TheWay has a `hercules` class, but it uses **device 20** and key ids **3201-3250**. That doesn't match ED's C-130J (CNI devices 25/26/27, ids 3001-3074), so it's for the older community **C-130H "Hercules" mod**, not this module. **TheWay doesn't support the ED C-130J**, so there's no proven sequence to copy.

## Update from a C-130J navigation tutorial (YouTube "dJMryIe54-0", transcript supplied by the user)

This corrects the steps above:
- **Getting to CUSTOM DATA:** INDX, then **NEXT PAGE** (3026), then CUSTOM DATA. The CUSTOM DATA LIST link is on the **second** INDEX page. The manual's "R2" is on that page.
- **Making the point:** type the waypoint name in the scratchpad, then **LSK L1**. The CUSTOM DATA page for that name opens.
- **The position goes in via the POSITION field (L2), not L1.** The video copies a coordinate into the scratchpad (cursor insert, or Alt-click on the map) and then presses "position". POSITION accepts **lat/long or MGRS**.
- **Elevation:** the ELEVATION field (L3).
- **Adding to the route:** LEGS (3019). Type the name, then press the LSK of the line where it should go ("just like in the Apache"). The new route shows in teal (MOD) until **EXEC** (3025) is pressed. Then it turns white (active).
- **Erasing:** ERASE on the route options page removes waypoints. DIR INTC to a point removes all the points before it. Then EXEC.

**Still unknown:** the exact text format of a lat/long in the scratchpad. The quickest way to find it: on the digital map, press **cursor insert/update**. That puts the cursor's coordinates into the scratchpad in the CNI's own format. A screenshot of that scratchpad gives the exact format to type.

## Confirmed from the CNI page scripts (`Cockpit\Scripts\CNI_MU\pages\*.lua`)

In these files, `add_left/right_cni_el2(n, ...)` puts text on display line n. Lines 1-2 belong to LSK 1 (label, then value), 3-4 to LSK 2, 5-6 to LSK 3, 7-8 to LSK 4, 9-10 to LSK 5, and 11-12 to LSK 6. "Left" means the L keys and "right" means the R keys.

1. **CUSTOM DATA is on INDEX page 2, R2.** `index_2.lua`: R1 = "NAV DATA>", **R2 = "CUSTOM DATA>"**. `index_1.lua` has no CUSTOM DATA, so the order is: **INDX (3016), NEXT PAGE (3026), R2 (3008)**, which gives the CUSTOM DATA LIST. Then the ident goes in with **L1 (3001)** (manual p283).
2. **CUSTOM DATA page** (`custom_data_detail.lua`):
   - **L1** = "LAT/LON" (display only, `%s%02.f^%02.f.%02.f %s%03.f^%02.f.%02.f`)
   - **L2** = "POSITION" (`%s`), where the scratchpad coordinate goes
   - **L3** = "ELEVATION" (`%0.fFT`)
   - L6 = return
   - R6 = "CUSTOM LIST>"

   So it's **position into L2 (3002)** and **elevation into L3 (3003)**.
3. **Scratchpad format:** there's **no Lua parser or formatter** for the scratchpad, nor for cursor insert/update. That's inside the C++ CNI device, so the format still has to be read off the cockpit. The quickest way: press cursor INSERT/UPDATE and look at the scratchpad. The display format is degrees, minutes and 2 decimals. MGRS is also accepted (per the video).
4. **LEGS page** (drawn by `dir_intc.lua`, title "%sLEGS %d"): five waypoint lines on **L1-L5** (names on lines 2/4/6/8/10), with a discontinuity line between them.
   - To add after the last point: type the ident into the **first empty line** (L1-L5), then go to the next page with NEXT (3026) once a page is full.
   - The scripts don't give a maximum number of legs.
5. **Erasing the route** (`route_gen.lua` = RTE 1): **L1 = ORIGIN** (`rte_origin`), R1 = DEST, L6 = "<LEGS n" or ERASE (`rte_legs_or_erase`), and R6 = ACTIVATE (`route_activate`).
   - The manual's whole-plan clear on the ground: **DEL (3028), then L1 (3001)** on RTE 1.
   - To get there: **LEGS (3019), then R6 (3012)** ("R6: Branches to RTE 1", p266).
   - ERASE (L6) only throws away a pending MOD (unexecuted) change.
   - Note that `route_legs.lua` is RTE page 2 (VIA/TO airway lines), not the LEGS page.

### Updated suggested flow (pilot CNI, device 25; all ids 3000 + n)

1. **Erase** (on the ground): LEGS 3019, R6 3012 (RTE 1), DEL 3028, L1 3001. If it shows MOD: EXEC 3025.
2. **For each point:**
   1. INDX 3016, NEXT 3026, R2 3008 (CUSTOM DATA LIST)
   2. type the name, L1 3001 (CUSTOM DATA page)
   3. type the coordinates (format still to confirm), **L2 3002** (POSITION)
   4. type the elevation in feet, **L3 3003**
3. **Route:** LEGS 3019. For each point, type the name and press the first empty line (L1-L5); NEXT 3026 after 5. Then **EXEC 3025**.
4. **First route on an empty plan:** RTE 1 may need an ORIGIN (L1) first. Using the first custom point as the origin is worth testing. Then ACTIVATE (R6) and EXEC.

## Confirmed in the cockpit by the user (2026-12-02), pilot CNI

**Custom waypoint**
1. INDX (3016), NEXT PAGE (3026): INDEX 2/2.
2. R2 (3008), CUSTOM DATA: the CUSTOM DATA LIST.
3. The "SHOW WAYPOINT" field has **5 boxes**, so the ident is at most **5 characters**.
4. Type the ident (e.g. `WP1`), then **L1**: the "WP1 CUSTOM DATA" page.
5. Type the coordinate as **`N3349.43E03529.43`** (N + DD + MM.mm, then E + DDD + MM.mm with a leading zero, 2 decimals, the dot typed, no spaces). It was **accepted**: both LAT/LON and POSITION show N33°49.43 E035°29.43. The LSK used wasn't stated; the tutorial says POSITION (**L2**).
6. Type the elevation in feet, then **L3**. It does **not** fill in by itself; the user typed 39.

**An empty route needs an ORIGIN first.** Typing WP1 + L1 on an empty LEGS page gave **INVALID ENTRY**.

The user's working way to set the origin (their own position, via a mark):
1. **MARK** key (3020): makes a mark at the present position.
2. **R6** (3012): MARK LIST.
3. **L1** (3001): mark 1, which copies the mark ident into the scratchpad.
4. **INDX** (3016), then **R1** (3007): ROUTE 1.
5. **L1** (3001): ORIGIN = the mark.
6. **LEGS** (3019). Type the waypoint name, then **L1**. Accepted: "DIR WP1 264° 0.1NM", with the next empty line below.

Notes:
- The NEXT/PREV page keys on LEGS flip between **LEGS 1 and LEGS 2** (route 1 and route 2). Reach route 1 with INDX > R1, not by paging.
- The user didn't mention EXEC or ACTIVATE for this first entry. Check whether the route shows MOD and needs EXEC (3025) after adding the points.
- Not tested yet: whether a custom ident (WP1) itself is accepted as ORIGIN. That would remove the MARK step.

**Loader flow:**
1. Erase (on the ground): LEGS, R6 (RTE 1), DEL, L1.
2. For each point: INDX, NEXT, R2, name, L1, coordinate, L2, elevation, L3.
3. Origin: MARK, R6, L1, INDX, R1, L1.
4. LEGS: for each point, the name into the next empty line (L1, L2 ... L5; NEXT after 5 is only for the same route's later pages; check this).
5. EXEC.
