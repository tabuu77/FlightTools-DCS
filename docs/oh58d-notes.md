# OH-58D Kiowa: waypoint loader notes

Researched 2026-12-02, read-only. **Nothing here has been tried in the cockpit yet.** Sources: the OH-58D guide in the module's `Doc` folder (PDF page numbers), the module's `Cockpit` Lua files, TheWay's Kiowa code and the SRS scripts on this PC.

## 1) Basics

- Unit type: `OH58D`.
- Press a key with 1 and release it with 0 (the cockpit buttons use the same id for both).
- Devices, counted from `devices.lua`: **right MFD 11** (pilot, right seat), **left MFD 23** (copilot, left seat), **keyboard (MFK) 14**, shared by both seats.
- TheWay waits 200 ms between keys. Start there.

| MFD key | id |
|---|---|
| L1-L5 | 3001-3005 |
| VSD / **HSD** (B1 / B2) | 3008 / **3009** |
| R1-R5 | 3013-3017 |

| MFK key | id |
|---|---|
| 1-9 | 3053-3061 |
| 0 | 3062 |
| A-Z | 3063-3088 |
| **ENTER** | **3089** |
| `.` | 3090 |
| **CLR** (clears the line) | **3091** |
| left arrow (backspace) / right arrow | 3092 / 3093 |
| space / minus | 3094 / 3095 |

These are the ids DCS's own key binds use (`inputTables.lua`), and TheWay uses the same set. The mouse-click ids (1-9 = 3006-3014, 0 = 3015, CLR 3017, ENTER 3023, A-Z = 3025-3050) are a second set on the same device. Use them only if the first set doesn't work.

## 2) Entering points

TheWay's sequence: HSD (3009), R2 (NAV SETUP), L4 (NEW WPT). For each point: L2, CLR, position, ENTER, L4, CLR, elevation, ENTER, R5 (STORE). Then VSD (3008).

TheWay never types the waypoint ID, so the Kiowa fills its **next free** slot. The owner wants new points to **overwrite from the first waypoint**, so our version should type the ID too. That step is not proven by TheWay:

1. HSD, R2, L4. The page opens with data entry already on at L1 (p196).
2. For each point:
   1. CLR, the ID, ENTER. If that fails, press L1 (3001) first.
   2. L2, CLR, position, ENTER.
   3. L4, CLR, elevation, ENTER.
   4. R5 to store. The page then moves to the next free slot, so the ID must be typed for every point.

**ID (p196):** `1W` or `12W`. Names work too: one digit plus up to 5 letters (`1HOME` style), or two digits plus up to 4 letters. An existing ID edits that point (p197). Whether `1HOME` replaces an existing `1W` needs a test. Use the player's name if there is one, otherwise `1W`, `2W`...

**Position:** the page has a UTM and a LAT/LON mode (R4 switches). Use UTM, like TheWay: zone, square and 4+4 digits, for example `31UDQ48251193`. The page shows it as `16R-FK-1234-1234`. If the page was left in LAT/LON the entry will fail; the mode is written under the title, which `list_indication` may be able to read (element `CT2`). Until then, tell the player to set UTM.

**Elevation:** the page layout shows metres (`91M`) in its UTM example.

**Limit:** the list holds 99 waypoints (p108).

## 3) Making it a route (optional, TheWay doesn't do this)

From p106-107 and p205. After storing the points: HSD, R2, L1 (ROUTE 1 SETUP). R4, `ALL`, ENTER clears the old route. Then L1 (ADD LEG), the point's ID, ENTER, for each point. Back on the HSD, R3 cycles the active route, L2 / L3 go to the next / previous point. Get the plain waypoints working first.

Waypoints used by a route can't be deleted (p198), but we overwrite instead of deleting.

## 4) Which seat

No seat value was found in the module's files. SRS gets the Kiowa seat from its own hook script (by slot), not from the cockpit. Try `GetDevice(0):get_current_seat()` as in the F-15E loader, and treat a missing answer as the pilot (device 11). **Which number means which seat needs a test.**

## 5) Grid converter

The saved points are lat/long, so the loader needs this. Tested in DCS's own `luae.exe`: it matched the Eiffel Tower's published grid (31U DQ 4825 1193), and the Washington Monument's to within one 10 m step.

```lua
-- WGS84 lat/long (decimal degrees) -> the Kiowa's grid text, e.g. "36SYD12345678" (10 m, cut off, not rounded).
local function mgrs8(lat, lon)
    local zone = math.floor((lon + 180) / 6) + 1
    if lat >= 56 and lat < 64 and lon >= 3 and lon < 12 then zone = 32 end              -- south Norway
    if lat >= 72 and lat < 84 and lon >= 0 and lon < 42 then                            -- Svalbard
        zone = lon < 9 and 31 or lon < 21 and 33 or lon < 33 and 35 or 37
    end
    local a, f, k0 = 6378137, 1 / 298.257223563, 0.9996
    local e2 = f * (2 - f)
    local ep2 = e2 / (1 - e2)
    local p = math.rad(lat)
    local l = math.rad(lon - (zone * 6 - 183))
    local s, c = math.sin(p), math.cos(p)
    local N, T, C, A = a / math.sqrt(1 - e2 * s * s), (s / c) ^ 2, ep2 * c * c, c * l
    local M = a * ((1 - e2 / 4 - 3 * e2 ^ 2 / 64 - 5 * e2 ^ 3 / 256) * p
        - (3 * e2 / 8 + 3 * e2 ^ 2 / 32 + 45 * e2 ^ 3 / 1024) * math.sin(2 * p)
        + (15 * e2 ^ 2 / 256 + 45 * e2 ^ 3 / 1024) * math.sin(4 * p)
        - (35 * e2 ^ 3 / 3072) * math.sin(6 * p))
    local E = 500000 + k0 * N * (A + (1 - T + C) * A ^ 3 / 6 + (5 - 18 * T + T ^ 2 + 72 * C - 58 * ep2) * A ^ 5 / 120)
    local Nn = k0 * (M + N * s / c * (A ^ 2 / 2 + (5 - T + 9 * C + 4 * C ^ 2) * A ^ 4 / 24
        + (61 - 58 * T + T ^ 2 + 600 * C - 330 * ep2) * A ^ 6 / 720))
    if lat < 0 then Nn = Nn + 10000000 end
    local bandIndex = math.min(math.floor((lat + 80) / 8), 19) + 1
    local band = ("CDEFGHJKLMNPQRSTUVWX"):sub(bandIndex, bandIndex)
    local colIndex = ((zone - 1) % 3) * 8 + math.floor(E / 100000)
    local col = ("ABCDEFGHJKLMNPQRSTUVWXYZ"):sub(colIndex, colIndex)
    local rowIndex = (math.floor(Nn / 100000) + (zone % 2 == 0 and 5 or 0)) % 20 + 1
    local row = ("ABCDEFGHJKLMNPQRSTUV"):sub(rowIndex, rowIndex)
    return string.format("%02d%s%s%s%04d%04d", zone, band, col, row, math.floor(E % 100000 / 10), math.floor(Nn % 100000 / 10))
end
return mgrs8
```

## 6) Check in the cockpit

1. Does a point typed with the ID step land in `1W`, and does a second run overwrite it?
2. Do names like `1HOME` work?
3. Do both seats work, each on its own MFD?
4. Is the 200 ms pace reliable?
