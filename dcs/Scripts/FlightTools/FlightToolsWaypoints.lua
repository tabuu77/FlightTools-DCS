-- Flight Tools waypoint loader for the CH-47F Chinook the A-10C/A-10C II and the F-16C.
-- Loaded by FlightToolsExport.lua (export environment). It returns a table with one function, tick(), which the export
-- script calls every frame.
--
-- How it works
--   * "grab NAME" (letters and digits only) names the new point.
--   * The in-game overlay (Scripts/Hooks/FlightToolsWaypointsHook.lua) and the Flight Tools app write one-word
--     requests to Scripts/FlightTools/waypoints/request.txt: grab, undo, clear, route, stop, seat left/right,
--     mode add/overwrite.
--   * Twice a second this file looks for that request file. It takes it (rename, then read), acts, and deletes it.
--   * The point list lives in Scripts/FlightTools/waypoints/points.txt, one point per line: name;lat;lon;elev_ft
--   * Progress and errors go to Scripts/FlightTools/waypoints/status.txt so the overlay and the app can show them.
--
-- Security rules this file follows
--   * No network at all. It only reads and writes those three small files in your own Saved Games folder.
--   * Requests are fixed words. Nothing in any file is ever run as code.
--   * It only presses CDU keys from fixed lists, and only while you sit in a CH-47F or an A-10C II:
--     CH-47F: CDU devices 2 and 3, and after Route six bezel keys on the seat's inner MFD (devices 6 and 8).
--     A-10C II: CDU device 9 and the AAP CDU page knob (device 22).
--     F-16C: the ICP and its DCS (dobber) switch, device 17.
--     OH-58D: the keyboard (device 14) and the seat's MFD (11 right, 23 left).
--   * Every call is wrapped in pcall, so an error here can never break DCS or other export scripts.

local M = {}

local lfs_ok, lfs = pcall(require, "lfs")
local DIR = lfs_ok and (lfs.writedir() .. "Scripts\\FlightTools\\waypoints\\") or nil

local MAX_POINTS = 89          -- ACP slots 1..89 (90..99 are the CDU's own marks)
local MAX_ROUTE = 125
local PRESS_TIME = 0.06        -- seconds a key is held down
local GAP_TIME = 0.08          -- seconds between keys
local FAST_PRESS, FAST_GAP = 0.05, 0.05   -- a little quicker once the old flight plan is erased
local PAGE_TIME = 0.35         -- extra wait after a key that changes the page

-- CDU devices (from Mods/aircraft/CH-47F/Cockpit/Scripts/devices.lua)
local CDU = { left = 2, right = 3 }

-- CDU key numbers. Command id = 3000 + number (command_defs.lua: Button_N).
local KEY = {
    L1 = 50, L2 = 51, L3 = 52, L4 = 53, L5 = 54, L6 = 55,
    R1 = 56, R2 = 57, R3 = 58, R4 = 59, R5 = 60, R6 = 61,
    IDX = 64, MARK = 65, MSN = 70, FPLN = 71, FD = 72, DIR = 73,
    LEFT = 4, RIGHT = 5, UP = 6, DOWN = 7, CLR = 8, SP = 9,
    ["."] = 20, ["/"] = 21, ["-"] = 22,
}
for d = 0, 9 do KEY[tostring(d)] = 10 + d end
for i = 0, 25 do KEY[string.char(65 + i)] = 23 + i end

-- A-10C II (Mods/aircraft/A-10C_2/Cockpit/Scripts, see docs/a10c2-cdu-notes.md). One CDU, device 9.
-- Its side keys are named by the row they point at: 3L/5L/7L/9L and 3R/5R/7R/9R.
local HOG_CDU, HOG_AAP = 9, 22
local HOG_MAX = 50              -- mission waypoints 1..50 (0 is the takeoff point)
local HOG_KEY = {
    L3 = 1, L5 = 2, L7 = 3, L9 = 4, R3 = 5, R5 = 6, R7 = 7, R9 = 8,
    WP = 11, CLR = 58,
}
for d = 1, 9 do HOG_KEY[tostring(d)] = 14 + d end
HOG_KEY["0"] = 24
for i = 0, 25 do HOG_KEY[string.char(65 + i)] = 27 + i end
local HOG_PAGE_KEYS = { WP = true, R3 = true, R7 = true }

-- F-16C (Mods/aircraft/F-16C/Cockpit/Scripts, see docs/f16c-icp-notes.md). ICP = device 17, command = 3000 + N.
local VIPER_ICP = 17
local VIPER_MAX = 25            -- navigation steerpoints 1..25
local VIPER_KEY = { LIST = 15, ENTR = 16, RCL = 17, RTN = 32, SEQ = 33, UP = 34, DOWN = 35 }
for d = 0, 9 do VIPER_KEY[tostring(d)] = 2 + d end
local VIPER_PAGE_KEYS = { LIST = true, RTN = true, SEQ = true }
-- The DCS (dobber) switch is two rockers: UP/DOWN and RTN/SEQ. Pressed with 1 the DOWN command did nothing in the
-- cockpit, so DOWN and RTN (the down/left halves) are pressed with -1, the same way as other DCS rockers.
local VIPER_VALUE = { DOWN = -1, RTN = -1 }

-- The inner glass screen (MFD) in front of each seat: right seat = MFD 2 (device 8), left seat = MFD 3 (device 6).
-- Bezel keys are Button_N too: T1-T7 = 1-7, R1-R9 = 8-16, B1-B7 = 17-23, L1-L9 = 24-32 (clickabledata.lua).
local MFD = { right = 8, left = 6 }
local MFD_KEY = {}
for i = 1, 7 do MFD_KEY["B" .. i] = 16 + i end
for i = 1, 9 do MFD_KEY["L" .. i] = 23 + i end

-- AH-64D (Mods/aircraft/AH-64D, see docs/ah64d-ku-notes.md). KU_INPUT (31) and MFD_INPUT_LEFT (46) are DCS's own
-- "routing" devices: they reach whichever seat the player sits in, so no seat setting is needed.
-- The cockpit buttons are bound to each seat's real devices (clickabledata.lua); the routing devices are for key
-- bindings only, so press the real ones: pilot KU 29 + right MPD 43, CPG KU 30 + right MPD 45.
local APACHE_KU = { [0] = 29, [1] = 30 }
local APACHE_MPD = { [0] = 43, [1] = 45 }
local APACHE_MAX = 50             -- W01..W50 (shared with hazards)
local APACHE_KEY = { CLR = 1, ENTER = 6 }
for i = 0, 25 do APACHE_KEY[string.char(65 + i)] = 7 + i end
for d = 1, 9 do APACHE_KEY[tostring(d)] = 32 + d end
APACHE_KEY["0"] = 43
local APACHE_PAGE_KEYS = { ENTER = true }
local APACHE_MPD_KEY = { TSD = 29, B6 = 13, B5 = 14, L1 = 24, L2 = 23, L3 = 22, L4 = 21, L5 = 20, L6 = 19 }

-- F/A-18C (Mods/aircraft/FA-18C, see docs/fa18c-ufc-notes.md). UFC device 25, AMPCD device 37 (showing the HSI).
local HORNET_UFC = 25
local HORNET_AMPCD = 37
local HORNET_MAX = 59             -- waypoints 0..58 (59 is the bullseye)
local HORNET_KEY = { CLR = 28, ENT = 29, O1 = 10, O2 = 11, O3 = 12, O4 = 13, O5 = 14 }
for d = 0, 9 do HORNET_KEY[tostring(d)] = 18 + d end
local HORNET_PAGE_KEYS = { ENT = true }
local HORNET_PB = {}
for i = 1, 20 do HORNET_PB["PB" .. i] = 10 + i end

-- F-15E (RAZBAM, unit F-15ESE, see docs/f15e-ufc-notes.md). Front UFC device 56 (rear 57). Ids are 3000 + n.
local STRIKE_UFC = 56
local STRIKE_MAX = 99
local STRIKE_KEY = { PB1 = 1, PB2 = 2, PB3 = 3, PB7 = 7, PB10 = 10, SHF = 33, CLR = 35, DATA = 37, MENU = 38,
    ["1"] = 20, ["2"] = 21, ["3"] = 22, ["4"] = 25, ["5"] = 26, ["6"] = 27, ["7"] = 30, ["8"] = 31, ["9"] = 32, ["0"] = 36 }
local STRIKE_PAGE_KEYS = { MENU = true, PB10 = true, PB1 = true }

-- C-130J (ED, unit C-130J-30, see docs/c130j-cdu-notes.md). CNIs: pilot 25, copilot 26, augmented crew 27.
-- Ids are 3000 + n, press 1 then release 0.
local HERC_MAX = 99
local HERC_KEY = { INDX = 16, LEGS = 19, MARK = 20, EXEC = 25, NEXT = 26, PREV = 27, DEL = 28, CLR = 29, ["."] = 40, ["/"] = 68 }
for i = 1, 6 do HERC_KEY["L" .. i] = i; HERC_KEY["R" .. i] = 6 + i end
for d = 0, 9 do HERC_KEY[tostring(d)] = 30 + d end
for i = 0, 25 do HERC_KEY[string.char(65 + i)] = 42 + i end
local HERC_PAGE_KEYS = {}   -- hercSteps waits after every page key itself
-- OH-58D Kiowa (Polychop, unit OH58D, see docs/oh58d-notes.md). MFDs: right seat (pilot) 11, left seat 23.
-- Keyboard (MFK) 14, shared. Ids are 3000 + n, press 1 then release 0 (the key-bind ids, as TheWay uses).
local KIOWA_MFK = 14
local KIOWA_MFD_DEV = { [0] = 11, [1] = 23 }
local KIOWA_MAX = 99
local KIOWA_KEY = { ENTER = 89, ["."] = 90, CLR = 91, [" "] = 94, ["-"] = 95 }
for d = 1, 9 do KIOWA_KEY[tostring(d)] = 52 + d end
KIOWA_KEY["0"] = 62
for i = 0, 25 do KIOWA_KEY[string.char(65 + i)] = 63 + i end
local KIOWA_PAGE_KEYS = { ENTER = true }
local KIOWA_MFD_KEY = { VSD = 8, HSD = 9 }
for i = 1, 5 do KIOWA_MFD_KEY["L" .. i] = i; KIOWA_MFD_KEY["R" .. i] = 12 + i end

local PAGE_KEYS = { IDX = true, FPLN = true, DIR = true, MSN = true, L6 = true, R6 = true, R1 = true }

-- ---------------------------------------------------------------- small helpers

local function safe(f, ...)
    local ok, r = pcall(f, ...)
    if ok then return r end
    return nil
end

local function ensureDir()
    if not DIR then return false end
    pcall(function() lfs.mkdir(lfs.writedir() .. "Scripts\\FlightTools") end)
    pcall(function() lfs.mkdir(DIR) end)
    return true
end

local function status(text)
    if not ensureDir() then return end
    pcall(function()
        local f = io.open(DIR .. "status.txt", "w")
        if f then f:write(os.time() .. "\n" .. tostring(text):gsub("[\r\n]", " ") .. "\n"); f:close() end
    end)
end

-- Names: A-Z and 0-9 only. The list keeps up to 12 characters (the A-10C II's limit); the Chinook takes 9.
local NAME_MAX = { ch47 = 9, a10c2 = 12, ah64 = 3, c130j = 5, oh58d = 5 }
local function cleanName(s, max)
    s = string.upper(tostring(s or "")):gsub("[^A-Z0-9]", "")
    return s:sub(1, max or 12)
end

local function readPoints()
    local list = {}
    if not DIR then return list end
    local f = io.open(DIR .. "points.txt", "r")
    if not f then return list end
    for line in f:lines() do
        local name, lat, lon, elev = line:match("^([^;]*);([^;]+);([^;]+);([^;]+)")
        lat, lon, elev = tonumber(lat), tonumber(lon), tonumber(elev)
        if lat and lon and elev and lat >= -90 and lat <= 90 and lon >= -180 and lon <= 180 and #list < MAX_POINTS then
            list[#list + 1] = { name = cleanName(name), lat = lat, lon = lon, elev = elev }
        end
    end
    f:close()
    return list
end

local function writePoints(list)
    if not ensureDir() then return end
    local f = io.open(DIR .. "points.txt", "w")
    if not f then return end
    for _, p in ipairs(list) do
        f:write(string.format("%s;%.7f;%.7f;%d\n", cleanName(p.name), p.lat, p.lon, math.floor(p.elev + 0.5)))
    end
    f:close()
end

-- settings.txt: seat=left|right (Chinook CDU / Kiowa MFD) and mode=add|overwrite (Route in the air). Other keys are
-- kept as they are when it is saved.
local function settings()
    local s = { seat = "right", mode = "add", _other = {} }
    if not DIR then return s end
    local f = io.open(DIR .. "settings.txt", "r")
    if not f then return s end
    for k, v in string.gmatch(f:read("*a") or "", "(%w+)=([^\r\n]*)") do
        if k == "seat" then if v == "left" or v == "right" then s.seat = v end
        elseif k == "mode" then if v == "add" or v == "overwrite" then s.mode = v end
        elseif #s._other < 20 then s._other[#s._other + 1] = k .. "=" .. v end
    end
    f:close()
    return s
end

local function saveSettings(s)
    if not ensureDir() then return end
    local f = io.open(DIR .. "settings.txt", "w")
    if f then
        f:write("seat=" .. s.seat .. "\nmode=" .. s.mode .. "\n")
        for _, line in ipairs(s._other or {}) do f:write(line .. "\n") end
        f:close()
    end
end

-- Degrees and decimal minutes, no spaces: N3133.247E06550.767 (the CH-47F's L/L entry format).
-- With dot=false: N3133247 (the A-10C II's format: thousandths of a minute, no decimal point).
local function ddm(value, pos, neg, degDigits, nodot)
    local hemi = value < 0 and neg or pos
    value = math.abs(value)
    local deg = math.floor(value)
    local min = (value - deg) * 60
    min = math.floor(min * 1000 + 0.5) / 1000
    if min >= 60 then deg = deg + 1; min = 0 end
    local t = string.format("%s%0" .. degDigits .. "d%06.3f", hemi, deg, min)
    return nodot and (t:gsub("%.", "")) or t
end

local function latLonText(p)
    return ddm(p.lat, "N", "S", 2) .. ddm(p.lon, "E", "W", 3)
end

-- What the Chinook CDU is typed: whole minutes, no decimals, no leading zero on E/W degrees, at least 4 digits a field.
-- N3152E6432 = N31 52' E064 32'. Rounding to the minute is within about half a mile, which the player says is plenty.
local function shortField(value, pos, neg)
    local hemi = value < 0 and neg or pos
    local total = math.floor(math.abs(value) * 60 + 0.5)    -- whole minutes
    return string.format("%s%02d%02d", hemi, math.floor(total / 60), total % 60)
end

local function chinookLatLon(p)
    return shortField(p.lat, "N", "S") .. shortField(p.lon, "E", "W")
end

-- "ch47", "a10c2" or nil
local function aircraft()
    local self = safe(LoGetSelfData)
    local n = self and self.Name
    if type(n) ~= "string" then return nil end
    if n:find("CH%-47") then return "ch47" end
    if n == "A-10C_2" or n == "A-10C" then return "a10c2" end
    if n:find("^F%-16C") then return "f16c" end
    if n:find("^AH%-64D") then return "ah64" end
    if n:find("^FA%-18C") then return "fa18c" end
    if n:find("^F%-15E") then return "f15e" end
    if n:find("^C%-130J") then return "c130j" end
    if n == "OH58D" then return "oh58d" end
    return nil
end
local function isChinook() return aircraft() == "ch47" end

-- ---------------------------------------------------------------- the key queue

local job = nil   -- { device, steps = { {key=...} or {wait=...} or {say=...} }, i, phase, at }

-- Which helicopter (and seat) the map screen was last set up in. LoGetPlayerPlaneId changes with every new spawn.
local screenSetFor = nil

-- Some servers give no plane id; then the seat alone is the key, and leaving the aircraft (death, slot change) clears
-- it (see M.tick), so a fresh spawn is set up again but the same helicopter never twice.
local function aircraftKey(seat)
    local id = safe(LoGetPlayerPlaneId)
    return tostring(id or "?") .. ":" .. tostring(seat)
end

-- Adding points in the air: what the last finished Route typed, and into which exact aircraft (LoGetPlayerPlaneId
-- changes on every spawn). Kept in memory only, so a new mission or a DCS restart always starts with the full list.
local routed = nil   -- { ac = "f16c", plane = id, sigs = { "name;lat;lon;elev", ... } }

local function pointSig(p)
    return string.format("%s;%.6f;%.6f;%d", p.name or "", p.lat, p.lon, math.floor(p.elev + 0.5))
end

-- The first point Route has to type. Only when you are in the very same aircraft as the last finished Route, and
-- your list starts with exactly the points it typed (nothing removed or changed), does Route skip them and add the
-- new ones after them. Otherwise it types the whole list from point 1.
local function firstNewPoint(ac, points)
    if settings().mode == "overwrite" then return 1 end
    local plane = safe(LoGetPlayerPlaneId)
    if not routed or plane == nil or routed.ac ~= ac or routed.plane ~= plane then return 1 end
    if #routed.sigs >= #points then return 1 end
    for i, sig in ipairs(routed.sigs) do
        if pointSig(points[i]) ~= sig then return 1 end
    end
    return #routed.sigs + 1
end

-- "Done" line: what was typed, e.g. "added 4 to 5" or "1 to 5".
local function rangeText(first, last, fmt)
    fmt = fmt or "%d"
    local a, b = string.format(fmt, first), string.format(fmt, last)
    return first == last and a or (a .. " to " .. b)
end

-- Last step of a Route: remember what was typed. Reached only if the job ran to the end (not after Stop).
local function rememberRoute(steps, ac, points)
    local sigs = {}
    for i, p in ipairs(points) do sigs[i] = pointSig(p) end
    steps[#steps + 1] = { routed = { ac = ac, plane = safe(LoGetPlayerPlaneId), sigs = sigs } }
end

local function typeText(steps, text, keys)
    keys = keys or KEY
    for c in tostring(text):gmatch(".") do
        if keys[c] then steps[#steps + 1] = { key = c } end
    end
end

local function press(steps, name) steps[#steps + 1] = { key = name } end
-- press and hold (a long CLR clears the whole scratchpad, including a leftover CONFIRM message)
local function hold(steps, name, seconds) steps[#steps + 1] = { key = name, hold = seconds } end
local function say(steps, text) steps[#steps + 1] = { say = text } end
local function wait(steps, seconds) steps[#steps + 1] = { wait = seconds } end
-- a bezel key on the seat's inner MFD
local function mfd(steps, name) steps[#steps + 1] = { mfd = name }; steps[#steps + 1] = { wait = 0.6 } end

-- Names as typed into the CDU: 2 to max letters/digits, starting with a letter, unique in the list (on the A-10C a
-- name that already exists makes the CDU jump to that point instead of renaming the new one). "" = no name.
local function cduNames(points, max)
    local used, out = {}, {}
    for n, p in ipairs(points) do
        local name = cleanName(p.name, max)
        if name ~= "" and not name:match("^%a") then name = cleanName("W" .. name, max) end
        if #name < 2 then name = "" end
        if name ~= "" and used[name] then
            local base, k = name, 2
            repeat name = base:sub(1, max - #tostring(k)) .. k; k = k + 1 until not used[name]
        end
        if name ~= "" then used[name] = true end
        out[n] = name
    end
    return out
end

-- Store the named points as ACPs so the flight plan can use them by name (a name only works on the FPLN page once
-- an ACP with that name exists). IDX > PROC/PATT (L6) > ACP LIST (L6), then per point: arrow UP to the next free
-- ACP, position + L1, /NAME + L2, elevation + L3 (elevation last: a new position resets it to 0). Guide p98-101.
local function acpSteps(steps, points, names, first)
    first = first or 1
    local count = 0
    for n in ipairs(points) do if n >= first and names[n] ~= "" then count = count + 1 end end
    if count == 0 then return end
    press(steps, "CLR")
    press(steps, "IDX"); press(steps, "L6"); press(steps, "L6"); wait(steps, 0.5)
    local k = 0
    for n, p in ipairs(points) do
        if n >= first and names[n] ~= "" then
            k = k + 1
            say(steps, string.format("Saving named point %d of %d (%s)", k, count, names[n]))
            press(steps, "UP"); wait(steps, 0.3)
            typeText(steps, chinookLatLon(p)); press(steps, "L1")
            typeText(steps, "/" .. names[n]); press(steps, "L2")
            typeText(steps, tostring(math.max(0, math.floor(p.elev + 0.5)))); press(steps, "L3")
        end
    end
end

-- New flight plan: FPLN > FPLN MGMT (L6) > ERASE FPLN (R1, twice to confirm), then for each point type its position
-- and press the line key next to END. END moves down one line per point (L2..L5) and
-- the page scrolls on after four.
local function routeSteps(steps, points, names, first)
    first = first or 1
    hold(steps, "CLR", 1.2); wait(steps, 0.5)
    if first == 1 then
    say(steps, "Erasing the old flight plan")
    -- slow on purpose: the CDU shows CONFIRM ERASE FPL after the first R1 and only takes the second R1 once it is up
    press(steps, "FPLN"); wait(steps, 0.6)
    press(steps, "L6"); wait(steps, 1.0)
    press(steps, "R1"); wait(steps, 1.5)
    press(steps, "R1"); wait(steps, 1.5)
    -- the CONFIRM message stays in the scratchpad after the erase; holding CLR for about a second clears it
    hold(steps, "CLR", 1.2); wait(steps, 0.8)
    end   -- Append: the plan stays; the new points go next to END after the ones already in it
    steps[#steps + 1] = { fast = true }
    -- named points are saved as ACPs first, then go into the plan as /NAME; points without a name go in by position
    acpSteps(steps, points, names, first)
    press(steps, "FPLN"); wait(steps, 1.0)
    -- The page shows 4 lines (L2..L5) and the arrow DOWN scrolls ONE line (seen in the cockpit: with a scroll of 4
    -- per page the points ended up 1,5,9,13,14,10,...). END is always the line after the last point, so keep it
    -- in view and type each new point next to it.
    local top = 1   -- plan line shown next to L2
    for n = first, #points do
        local p = points[n]
        if n > MAX_ROUTE then break end
        say(steps, string.format("Adding point %d of %d to the route", n, #points))
        while n > top + 3 do press(steps, "DOWN"); top = top + 1 end
        typeText(steps, names[n] ~= "" and ("/" .. names[n]) or chinookLatLon(p))
        press(steps, "L" .. (n - top + 2))
    end
end

-- The player's own sequence that makes the inner MFD show the flight plan map: B1, B2, B4, L2, B4, B4.
-- It toggles things, so it only works on a screen that is still as DCS set it: done once per helicopter, never again.
-- If the screen gets changed later, the player sets it back by hand.
local function mfdSetupSteps(steps, key)
    -- marked before the keys, so a Stop half way through never makes the next Route run it again
    if key then steps[#steps + 1] = { mark = key } end
    say(steps, "Setting up the map screen")
    wait(steps, 0.5)
    for _, k in ipairs({ "B1", "B2", "B4", "L2", "B4", "B4" }) do mfd(steps, k) end
end

-- A-10C II: add each point as a NEW mission waypoint; the flight plan is not touched.
-- AAP CDU page knob to OTHER (so the WP key works), WP > WAYPOINT (R3), then per point: copy to the next free mission
-- slot (R7), latitude + 7L, longitude + 9L, elevation + 5L, name + 3R (flight manual p285-287, p552-553).
local HOG_AAP_OTHER = 0.0   -- AAP PAGE knob position OTHER (verify in the cockpit)

local function hogSteps(steps, points, first)
    first = first or 1
    steps[#steps + 1] = { knob = HOG_AAP, value = HOG_AAP_OTHER }
    wait(steps, 0.3)
    press(steps, "CLR"); press(steps, "WP"); press(steps, "R3")
    steps[#steps + 1] = { fast = true, press = 0.04, gap = 0.035 }
    local names = cduNames(points, NAME_MAX.a10c2)
    for n = first, #points do
        local p = points[n]
        say(steps, string.format("Adding waypoint %d of %d", n, #points))
        press(steps, "CLR")
        press(steps, "R7")                                   -- copy to the next free mission waypoint
        typeText(steps, ddm(p.lat, "N", "S", 2, true), HOG_KEY); press(steps, "L7")
        typeText(steps, ddm(p.lon, "E", "W", 3, true), HOG_KEY); press(steps, "L9")
        typeText(steps, tostring(math.max(0, math.floor(p.elev + 0.5))), HOG_KEY); press(steps, "L5")
        if names[n] ~= "" then typeText(steps, names[n], HOG_KEY); steps[#steps + 1] = { key = "R3", nopause = true } end
    end
end

local function startHog()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > HOG_MAX then status(string.format("Too many points: %d. The A-10C has %d mission waypoints.", #points, HOG_MAX)); return end
    local steps = {}
    local first = firstNewPoint("a10c2", points)
    hogSteps(steps, points, first)
    rememberRoute(steps, "a10c2", points)
    local added = #points - first + 1
    say(steps, string.format("Done: %d waypoint%s added.", added, added == 1 and "" or "s"))
    job = { aircraft = "a10c2", hands = "HANDS OFF CDU", device = HOG_CDU, keys = HOG_KEY, pageKeys = HOG_PAGE_KEYS, steps = steps, i = 1, phase = "down", at = os.clock() }
    status("HANDS OFF CDU - adding waypoints")
end

-- F-16C: write the points over steerpoints 1, 2, 3 ... on the DEST DIR page, which edits any steerpoint without
-- changing the one you steer to (guide p207, p212-213): RTN, LIST, 1 (DEST), SEQ (DEST DIR), then per point:
-- number + ENTR, DOWN, N/S (2/8) + DDMMmmm + ENTR, DOWN, E/W (6/4) + DDDMMmmm + ENTR, DOWN, elevation (ft) + ENTR,
-- then UP x3 back to the number field. No names: F-16 steerpoints have none.
local function viperSteps(steps, points, first)
    first = first or 1
    -- The dobber needs a longer press than the keys (a 0.05 s tap was ignored; 0.2 s worked). The digits go in fast.
    local function dob(name) hold(steps, name, 0.12); wait(steps, 0.12) end
    dob("RTN"); press(steps, "LIST"); press(steps, "1"); wait(steps, 0.15); dob("SEQ"); wait(steps, 0.15)
    steps[#steps + 1] = { fast = true, press = 0.025, gap = 0.025 }   -- digits faster still; the dobber keeps its own hold
    for n = first, #points do
        local p = points[n]
        say(steps, string.format("Steerpoint %d of %d", n, #points))
        if n > first then dob("UP"); dob("UP"); dob("UP") end
        typeText(steps, tostring(n), VIPER_KEY); press(steps, "ENTR"); wait(steps, 0.1)
        local lat = ddm(p.lat, "N", "S", 2, true)
        local lon = ddm(p.lon, "E", "W", 3, true)
        dob("DOWN")
        press(steps, lat:sub(1, 1) == "N" and "2" or "8"); typeText(steps, lat:sub(2), VIPER_KEY); press(steps, "ENTR"); wait(steps, 0.07)
        dob("DOWN")
        press(steps, lon:sub(1, 1) == "E" and "6" or "4"); typeText(steps, lon:sub(2), VIPER_KEY); press(steps, "ENTR"); wait(steps, 0.07)
        dob("DOWN")
        typeText(steps, tostring(math.max(0, math.floor(p.elev + 0.5))), VIPER_KEY); press(steps, "ENTR"); wait(steps, 0.07)
    end
    dob("RTN")
end

local function startViper()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > VIPER_MAX then status(string.format("Too many points: %d. The F-16 has %d steerpoints for a route.", #points, VIPER_MAX)); return end
    local steps = {}
    local first = firstNewPoint("f16c", points)
    viperSteps(steps, points, first)
    rememberRoute(steps, "f16c", points)
    if first > 1 then
        say(steps, first == #points and string.format("Done: added steerpoint %d.", first)
            or string.format("Done: added steerpoints %d to %d.", first, #points))
    else
        say(steps, string.format("Done: steerpoints 1 to %d.", #points))
    end
    job = { aircraft = "f16c", hands = "HANDS OFF ICP", device = VIPER_ICP, keys = VIPER_KEY, values = VIPER_VALUE, pageKeys = VIPER_PAGE_KEYS, steps = steps, i = 1, phase = "down", at = os.clock() }
    status(first > 1 and string.format("HANDS OFF ICP - adding steerpoints from %d", first) or "HANDS OFF ICP - entering steerpoints")
end

-- AH-64D lat/long as the KU takes it: one string, hundredths of a minute, no dot: N421445E0420288 (manual p297).
local function apacheField(value, pos, neg, degDigits)
    local hemi = value < 0 and neg or pos
    local total = math.floor(math.abs(value) * 6000 + 0.5)      -- hundredths of a minute
    local deg = math.floor(total / 6000)
    return string.format("%s%0" .. degDigits .. "d%04d", hemi, deg, total - deg * 6000)
end

-- Delete W01..W(count) so ADD refills exactly those slots (manual p303-304): POINT> (L1), index on the KU, ENTER,
-- DEL (L4), YES (L3). An empty slot makes the KU flash "invalid" until any key: the CLR after ENTER acknowledges it.
local function apacheDeleteSteps(steps, count)
    steps[#steps + 1] = { fast = true, press = 0.05, gap = 0.05 }
    for n = 1, count do
        say(steps, string.format("Clearing old waypoint W%02d", n))
        steps[#steps + 1] = { mfd = "L4" }; wait(steps, 0.3)   -- DEL
        steps[#steps + 1] = { mfd = "L1" }; wait(steps, 0.3)   -- POINT>
        typeText(steps, string.format("W%02d", n), APACHE_KEY); press(steps, "ENTER"); press(steps, "CLR")
        steps[#steps + 1] = { mfd = "L3" }; wait(steps, 0.3)   -- YES (only there if the point exists)
        -- A missing point leaves the page in DEL mode: leave and re-open POINT so the next step starts clean.
        steps[#steps + 1] = { mfd = "TSD" }; wait(steps, 0.5)
        steps[#steps + 1] = { mfd = "B6" }; wait(steps, 0.5)
    end
end

-- AH-64D: delete the old waypoints, then add the new ones from W01 (TSD > POINT > ADD, manual p295-298; same per-point
-- order as TheWay). After ALTITUDE is entered the page drops back to review, so ADD is pressed again for every point.
local function apacheSteps(steps, points, first)
    first = first or 1
    steps[#steps + 1] = { mfd = "TSD" }; wait(steps, 0.6)
    steps[#steps + 1] = { mfd = "B6" }; wait(steps, 0.6)       -- POINT
    if first == 1 then apacheDeleteSteps(steps, #points) end    -- Append: W01.. stay, the new ones take the next W

    steps[#steps + 1] = { fast = true, press = 0.05, gap = 0.05 }
    local names = cduNames(points, NAME_MAX.ah64)
    for n = first, #points do
        local p = points[n]
        say(steps, string.format("Adding waypoint %d of %d", n, #points))
        steps[#steps + 1] = { mfd = "L2" }; wait(steps, 0.3)   -- ADD
        steps[#steps + 1] = { mfd = "L3" }; wait(steps, 0.3)   -- type WP
        steps[#steps + 1] = { mfd = "L1" }; wait(steps, 0.3)   -- IDENT>
        typeText(steps, "WP", APACHE_KEY); press(steps, "ENTER")
        typeText(steps, names[n], APACHE_KEY); press(steps, "ENTER")
        press(steps, "CLR")
        typeText(steps, apacheField(p.lat, "N", "S", 2) .. apacheField(p.lon, "E", "W", 3), APACHE_KEY); press(steps, "ENTER")
        press(steps, "CLR")
        typeText(steps, tostring(math.max(0, math.floor(p.elev + 0.5))), APACHE_KEY); press(steps, "ENTER")
        wait(steps, 0.3)
    end
end

-- 0 = pilot (rear), 1 = CPG (front): the "SEAT" cockpit value, as DCS-BIOS/SRS read it.
local function apacheSeat()
    local seat
    pcall(function() seat = get_param_handle("SEAT"):get() end)
    if seat == nil then
        local params = safe(list_cockpit_params)
        local v = type(params) == "string" and params:match("SEAT:%s*\"?(%-?[%d%.]+)")
        seat = v and tonumber(v)
    end
    if seat == nil then pcall(function() seat = GetDevice(0):get_current_seat() end) end
    return (tonumber(seat) or 0) >= 0.5 and 1 or 0
end

local function startApache()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > APACHE_MAX then status(string.format("Too many points: %d. The Apache has %d waypoints.", #points, APACHE_MAX)); return end
    local steps = {}
    local first = firstNewPoint("ah64", points)
    apacheSteps(steps, points, first)
    rememberRoute(steps, "ah64", points)
    say(steps, (first > 1 and (first == #points and "Done: added waypoint " or "Done: added waypoints ") or "Done: waypoints ") .. rangeText(first, #points, "W%02d") .. ".")
    local seat = apacheSeat()
    job = { aircraft = "ah64", hands = "HANDS OFF KU", device = APACHE_KU[seat], keys = APACHE_KEY, pageKeys = APACHE_PAGE_KEYS,
            mfd = APACHE_MPD[seat], mfdKeys = APACHE_MPD_KEY, steps = steps, i = 1, phase = "down", at = os.clock() }
    status(first > 1 and "HANDS OFF KU - adding waypoints" or "HANDS OFF KU - clearing old waypoints")
end

-- F/A-18C, PRECISE on (HSI DATA > WYPT): degrees + minutes, ENT, then ten-thousandths of a minute, ENT (guide p140-141).
-- Returns hemisphere key, "DDMM" or "DDDMM", "mmmm".
local function hornetField(value, pos, neg, degDigits)
    local hemi = value < 0 and neg or pos
    local total = math.floor(math.abs(value) * 600000 + 0.5)    -- ten-thousandths of a minute
    local deg = math.floor(total / 600000)
    local rest = total - deg * 600000
    local min = math.floor(rest / 10000)
    return hemi, string.format("%0" .. degDigits .. "d%02d", deg, min), string.format("%04d", rest - min * 10000)
end

-- F/A-18C: overwrite the waypoints after the selected one, from the HSI DATA > WYPT page: per point next waypoint (PB12),
-- UFC (PB5), POSN (option 1), lat, lon, ELEV (option 3) > FEET (option 1), elevation, CLR, next waypoint (PB12).
local function hornetSteps(steps, points, first, seek)
    first = first or 1
    local function pb(name, w) steps[#steps + 1] = { mfd = name }; wait(steps, w or 0.3) end
    -- Get to HSI > DATA > WYPT from whatever page is open, turn PRECISE on, check DCML (read from the screen).
    steps[#steps + 1] = { hornetPage = true }
    if seek then steps[#steps + 1] = { seek = seek }; wait(steps, 0.5) end
    press(steps, "CLR"); press(steps, "CLR")
    steps[#steps + 1] = { fast = true, press = 0.05, gap = 0.06 }   -- slowed 2026-12-04 (was 0.025, user: "too fast"); ENT and page keys keep their own pauses
    -- Start at the waypoint after the one the player has selected (the arrows wrap 59 -> 0, so we can't count down to 0).
    -- One waypoint's entry: UFC (PB5), POSN, lat, lon, ELEV > FEET, elevation. Built as its own list so it can be
    -- typed again if the read-back doesn't match.
    local function entry(p)
        local t = {}
        t[#t + 1] = { mfd = "PB5" }; wait(t, 0.8); press(t, "O1"); wait(t, 0.2)    -- UFC, POSN
        local h, dm, dec = hornetField(p.lat, "2", "8", 2)
        press(t, h); typeText(t, dm, HORNET_KEY); press(t, "ENT"); wait(t, 1.0); typeText(t, dec, HORNET_KEY); press(t, "ENT"); wait(t, 1.0)
        h, dm, dec = hornetField(p.lon, "6", "4", 3)
        press(t, h); typeText(t, dm, HORNET_KEY); press(t, "ENT"); wait(t, 1.0); typeText(t, dec, HORNET_KEY); press(t, "ENT"); wait(t, 1.0)
        press(t, "O3"); wait(t, 0.2); press(t, "O1"); wait(t, 0.2)                  -- ELEV, FEET
        typeText(t, tostring(math.max(0, math.floor(p.elev + 0.5))), HORNET_KEY); press(t, "ENT")
        press(t, "CLR"); wait(t, 0.5)
        return t
    end
    for n = first, #points do
        local p = points[n]
        say(steps, string.format("Waypoint %d of %d", n, #points))
        pb("PB12", 0.5)
        for _, st in ipairs(entry(p)) do steps[#steps + 1] = st end
        -- Read it back from the screen; a lost key shows up here instead of as a silent empty waypoint.
        local _, latDm, latDec = hornetField(p.lat, "N", "S", 2)
        local _, lonDm, lonDec = hornetField(p.lon, "E", "W", 3)
        steps[#steps + 1] = { verify = { lat = tonumber(latDm .. latDec), lon = tonumber(lonDm .. lonDec) }, n = n, redo = entry(p) }
    end
end

local function startHornet()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > HORNET_MAX then status(string.format("Too many points: %d. The Hornet has 60 waypoints.", #points)); return end
    local steps = {}
    -- Append carries on after the selected waypoint, which is the last one the previous Route wrote (unless you
    -- picked another one since).
    local first = firstNewPoint("fa18c", points)
    local seek = nil
    if first > 1 then
        seek = routed and routed.wpt and math.floor(routed.wpt + 0.5)
        if not seek then status("Can't tell which waypoint your last Route ended on. Switch the bar to Replace and press Route again."); return end
    end
    hornetSteps(steps, points, first, seek)
    rememberRoute(steps, "fa18c", points)
    local added = #points - first + 1
    say(steps, first > 1 and string.format("Done: added %d waypoint%s after the selected one.", added, added == 1 and "" or "s")
        or string.format("Done: %d waypoint%s entered, starting after the selected one.", #points, #points == 1 and "" or "s"))
    job = { aircraft = "fa18c", hands = "HANDS OFF UFC", device = HORNET_UFC, keys = HORNET_KEY, pageKeys = HORNET_PAGE_KEYS,
            mfd = HORNET_AMPCD, mfdKeys = HORNET_PB, steps = steps, i = 1, phase = "down", at = os.clock() }
    status("HANDS OFF UFC - entering waypoints")
end

-- F-15E: overwrite steerpoints 1A, 2A ... (same keys and order as TheWay). The steerpoint you fly to can't be edited
-- (manual p256), so first steer to the base point B (MENU 1: SHF 3 = B, PB 10). A second PB 10 with an empty scratchpad
-- opens Point Data (p255). Per point: n SHF A + PB 1, SHF N/S (2/8) + DDMMmmm + PB 2, SHF E/W (6/4) + DDDMMmmm + PB 3,
-- feet + PB 7. At the end steer to 1A again (MENU, 1, SHF A, PB 10).
local function strikeSteps(steps, points, first)
    first = first or 1
    steps[#steps + 1] = { fast = true, press = 0.05, gap = 0.1 }
    press(steps, "CLR"); press(steps, "CLR"); press(steps, "CLR"); press(steps, "MENU")
    press(steps, "SHF"); press(steps, "3"); press(steps, "PB10")                        -- steer to B
    press(steps, "PB10")                                                                 -- Point Data
    for n = first, #points do
        local p = points[n]
        say(steps, string.format("Steerpoint %dA (%d of %d)", n, n, #points))
        typeText(steps, tostring(n), STRIKE_KEY); press(steps, "SHF"); press(steps, "1"); press(steps, "PB1")   -- nA
        local lat = ddm(p.lat, "N", "S", 2, true)
        local lon = ddm(p.lon, "E", "W", 3, true)
        press(steps, "SHF"); press(steps, lat:sub(1, 1) == "N" and "2" or "8"); typeText(steps, lat:sub(2), STRIKE_KEY); press(steps, "PB2")
        press(steps, "SHF"); press(steps, lon:sub(1, 1) == "E" and "6" or "4"); typeText(steps, lon:sub(2), STRIKE_KEY); press(steps, "PB3")
        typeText(steps, tostring(math.max(1, math.floor(p.elev + 0.5))), STRIKE_KEY); press(steps, "PB7")
    end
    press(steps, "MENU"); press(steps, "1"); press(steps, "SHF"); press(steps, "1"); press(steps, "PB10")   -- steer to 1A
end

-- 0 = front (pilot, UFC 56), 1 = rear (WSO, UFC 57).
local function strikeSeat()
    local seat
    pcall(function() seat = GetDevice(0):get_current_seat() end)
    return (tonumber(seat) or 0) >= 0.5 and 57 or 56
end

local function startStrike()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > STRIKE_MAX then status(string.format("Too many points: %d.", #points)); return end
    local steps = {}
    local first = firstNewPoint("f15e", points)
    strikeSteps(steps, points, first)
    rememberRoute(steps, "f15e", points)
    say(steps, (first > 1 and (first == #points and "Done: added steerpoint " or "Done: added steerpoints ") or "Done: steerpoints ") .. rangeText(first, #points, "%dA") .. ", steering to 1A.")
    job = { aircraft = "f15e", hands = "HANDS OFF UFC", device = strikeSeat(), keys = STRIKE_KEY, pageKeys = STRIKE_PAGE_KEYS,
            steps = steps, i = 1, phase = "down", at = os.clock() }
    status("HANDS OFF UFC - entering steerpoints")
end

-- C-130J lat/long as the CNI takes it: N3349.43E03529.43 (hundredths of a minute, with the dot; seen in the cockpit).
local function hercField(value, pos, neg, degDigits)
    local hemi = value < 0 and neg or pos
    local total = math.floor(math.abs(value) * 6000 + 0.5)      -- hundredths of a minute
    local deg = math.floor(total / 6000)
    local rest = total - deg * 6000
    return string.format("%s%0" .. degDigits .. "d%02d.%02d", hemi, deg, math.floor(rest / 100), rest % 100)
end

-- Every point needs a name on the C-130J (LEGS only takes idents). No name given: WP1, WP2 ...
local function hercNames(points)
    local names = cduNames(points, NAME_MAX.c130j)
    local used = {}
    for _, n in ipairs(names) do if n ~= "" then used[n] = true end end
    for i in ipairs(points) do
        if names[i] == "" then
            local k, name = i, "WP" .. i
            while used[name] do k = k + 1; name = "WP" .. k end
            names[i] = name; used[name] = true
        end
    end
    return names
end

-- C-130J, the player's own sequence (seen in the cockpit):
--   1. New plan from where you are: MARK, MARK LIST (R6), mark 1 (L1) into the scratchpad, INDX > ROUTE 1 (R1),
--      ORIGIN (L1). A new origin starts route 1 over, so this is also the erase. LEGS refuses points on a route with
--      no origin (INVALID ENTRY).
--   2. Each point as a custom waypoint: INDX > NEXT PAGE > CUSTOM DATA (R2), name + L1, lat/long + L2 (POSITION;
--      L1 LAT/LON only shows it), feet + L3.
--      A name that already exists opens that point, so it is simply overwritten.
--   3. LEGS: name + the line key of the next empty line (L1..L5, then the next page), EXEC at the end.
local function hercSteps(steps, points, names)
    -- CLR takes one character per press; held over a second it empties the whole scratchpad (and any message).
    local function clear() hold(steps, "CLR", 1.1); wait(steps, 0.2) end
    -- The CNI drops keys typed while a page is still changing (a "WP1" came out as "W1"), so: a wait after every page
    -- key, then quick digits.
    steps[#steps + 1] = { fast = true, press = 0.04, gap = 0.05 }
    local function page(key) press(steps, key); wait(steps, 0.4) end
    clear()
    say(steps, "Starting a new route from your position")
    page("MARK"); page("R6"); page("L1")
    page("INDX"); page("R1"); page("L1")
    clear()
    for n, p in ipairs(points) do
        say(steps, string.format("Saving point %d of %d (%s)", n, #points, names[n]))
        clear()
        page("INDX"); page("NEXT"); page("R2")
        typeText(steps, names[n], HERC_KEY); page("L1")
        typeText(steps, hercField(p.lat, "N", "S", 2) .. hercField(p.lon, "E", "W", 3), HERC_KEY); page("L2")
        typeText(steps, tostring(math.max(0, math.floor(p.elev + 0.5))), HERC_KEY); page("L3")
    end
    clear()
    page("LEGS")
    for n in ipairs(points) do
        say(steps, string.format("Adding %s to the route (%d of %d)", names[n], n, #points))
        local line = (n - 1) % 5 + 1
        if n > 1 and line == 1 then page("NEXT") end
        typeText(steps, names[n], HERC_KEY); page("L" .. line)
    end
    press(steps, "EXEC")
end

local function hercSeat()
    local seat
    pcall(function() seat = GetDevice(0):get_current_seat() end)
    seat = tonumber(seat) or 0
    if seat >= 1.5 then return 27 end
    return seat >= 0.5 and 26 or 25
end

local function startHerc()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > HERC_MAX then status(string.format("Too many points: %d.", #points)); return end
    local steps = {}
    hercSteps(steps, points, hercNames(points))
    say(steps, string.format("Done: new route, %d point%s.", #points, #points == 1 and "" or "s"))
    job = { aircraft = "c130j", hands = "HANDS OFF CNI", device = hercSeat(), keys = HERC_KEY, pageKeys = HERC_PAGE_KEYS,
            steps = steps, i = 1, phase = "down", at = os.clock() }
    status("HANDS OFF CNI - entering waypoints")
end

-- WGS84 lat/long -> the Kiowa's grid text, e.g. "31UDQ48251193" (10 m, cut off like the MFD shows it).
-- Tested against published grids in DCS's own Lua (docs/oh58d-notes.md).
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

-- Kiowa waypoint ID: the slot number plus letters, 6 characters at most (1W, 12W, 1HOME, 12HOM). The name's
-- letters are used if there are any, otherwise W. Typing an ID that exists edits that point, so Route overwrites
-- from 1W upward.
local function kiowaId(n, name)
    local letters = tostring(name or ""):gsub("[^A-Z]", "")
    local room = n < 10 and 5 or 4
    if letters == "" then letters = "W" end
    return tostring(n) .. letters:sub(1, room)
end

-- OH-58D, from the manual (p196) and TheWay: HSD, NAV SETUP (R2), NEW WPT (L4). Per point: ID (L1), grid (L2),
-- STORE (R5). After STORE the page moves to the next free slot, so the ID is typed every time.
local function kiowaSteps(steps, points, first)
    first = first or 1
    steps[#steps + 1] = { fast = true, press = 0.04, gap = 0.05 }   -- sped up 2026-12-03 (was 0.08 / 0.15)
    -- MFD buttons that only pick a field wait 0.3 s; the ones that change the page keep the usual 0.6 s.
    local function field(name) steps[#steps + 1] = { mfd = name }; steps[#steps + 1] = { wait = 0.3 } end
    mfd(steps, "HSD"); mfd(steps, "R2"); mfd(steps, "L4")
    for n = first, #points do
        local p = points[n]
        local id = kiowaId(n, p.name)
        say(steps, string.format("Waypoint %s (%d of %d)", id, n, #points))
        field("L1"); press(steps, "CLR"); typeText(steps, id, KIOWA_KEY); press(steps, "ENTER")
        field("L2"); press(steps, "CLR"); typeText(steps, mgrs8(p.lat, p.lon), KIOWA_KEY); press(steps, "ENTER")
        -- No elevation step: the Kiowa fills it in from its own terrain data when the grid is entered (seen in the
        -- cockpit 2026-12-03), so typing ours would only overwrite it.
        mfd(steps, "R5")
    end
    -- Make them Route 1 (manual p106-107): HSD, NAV SETUP (R2), ROUTE 1 SETUP (L1). R4 + ALL + ENTER clears the old
    -- legs, then ADD LEG (L1) + ID + ENTER for each point, so NEXT/PREV on the HSD step through them.
    say(steps, "Building route 1")
    mfd(steps, "HSD"); mfd(steps, "R2"); mfd(steps, "L1")
    -- Append keeps the legs that are there and adds the new ones after them.
    if first == 1 then mfd(steps, "R4"); press(steps, "CLR"); typeText(steps, "ALL", KIOWA_KEY); press(steps, "ENTER") end
    for n = first, #points do
        local p = points[n]
        field("L1"); press(steps, "CLR"); typeText(steps, kiowaId(n, p.name), KIOWA_KEY); press(steps, "ENTER")
    end
    mfd(steps, "HSD")
end

-- 0 = right seat (pilot, MFD 11), 1 = left seat (MFD 23). The cockpit doesn't report the seat (get_current_seat
-- said right from the left seat in the 2026-12-03 test), so the bar's seat switch (R MFD / L MFD) picks it.
local function kiowaSeat()
    return settings().seat == "left" and 1 or 0
end

local function startKiowa()
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    if #points > KIOWA_MAX then status(string.format("Too many points: %d.", #points)); return end
    local steps = {}
    local first = firstNewPoint("oh58d", points)
    kiowaSteps(steps, points, first)
    rememberRoute(steps, "oh58d", points)
    say(steps, (first > 1 and (first == #points and "Done: added waypoint " or "Done: added waypoints ") or "Done: waypoints ") .. rangeText(first, #points) .. ".")
    job = { aircraft = "oh58d", hands = "HANDS OFF MFD/KEYBOARD", device = KIOWA_MFK, mfd = KIOWA_MFD_DEV[kiowaSeat()],
            mfdKeys = KIOWA_MFD_KEY, keys = KIOWA_KEY, pageKeys = KIOWA_PAGE_KEYS,
            steps = steps, i = 1, phase = "down", at = os.clock() }
    status("HANDS OFF MFD/KEYBOARD - entering waypoints")
end

local function startRoute()
    if job then status("Busy. Press Stop first."); return end
    local ac = aircraft()
    if ac == "a10c2" then startHog(); return end
    if ac == "f16c" then startViper(); return end
    if ac == "ah64" then startApache(); return end
    if ac == "fa18c" then startHornet(); return end
    if ac == "f15e" then startStrike(); return end
    if ac == "c130j" then startHerc(); return end
    if ac == "oh58d" then startKiowa(); return end
    if ac ~= "ch47" then status("Sit in a CH-47F, a C-130J, an OH-58D, an AH-64D, an F/A-18C, an F-15E, an A-10C/C II or an F-16C first (some servers also hide which aircraft you fly)."); return end
    local points = readPoints()
    if #points == 0 then status("No points yet. Open the F10 map, put the crosshair on a spot and press Mark."); return end
    local s = settings()
    local steps = {}
    -- Erasing the old flight plan is always the very first thing Route does (Replace, or a new helicopter).
    local first = firstNewPoint("ch47", points)
    routeSteps(steps, points, cduNames(points, NAME_MAX.ch47), first)
    rememberRoute(steps, "ch47", points)
    -- show the new flight plan on the inner glass screen (the player's own sequence): B1, B2, B4, L2, B4, B4.
    -- Only once per helicopter and seat: a new spawn (after a crash, or a new slot) gets a new id, so it is set up
    -- again there, but a second Route in the same helicopter leaves the screen as it is.
    local key = aircraftKey(s.seat)
    if key ~= screenSetFor then mfdSetupSteps(steps, key) end
    say(steps, first > 1 and ((first == #points and "Done: added point " or "Done: added points ") .. rangeText(first, #points) .. " to the route.")
        or string.format("Done: new route, %d points.", #points))
    job = { device = CDU[s.seat], mfd = MFD[s.seat], steps = steps, i = 1, phase = "down", at = os.clock() }
    status(first > 1 and "HANDS OFF CDU - adding points" or "HANDS OFF CDU - erasing the flight plan")
end

-- A cockpit value by name (list_cockpit_params), as a number, or nil.
local function cockpitNumber(name)
    local params = safe(list_cockpit_params)
    local v = type(params) == "string" and params:match(name .. ":%s*\"?(%-?[%d%.]+)")
    return v and tonumber(v)
end
-- The Hornet's center screen as text (list_indication(4)): each element's name on one line, its value on the next.
local HORNET_SCREEN = 4
local function hornetScreen()
    local text = safe(list_indication, HORNET_SCREEN)
    return type(text) == "string" and text or ""
end
local function screenValue(text, name)
    local v = text:match("\n" .. name .. "\n([^\n]*)") or text:match("^" .. name .. "\n([^\n]*)")
    return v
end
local function hornetSelected()
    local v = screenValue(hornetScreen(), "WYPT_Page_Number")
    return v and tonumber(v:match("%d+"))
end

local function runJob()
    if not job then return end
    local now = os.clock()
    if now < job.at then return end
    local step = job.steps[job.i]
    if not step then job = nil; return end
    if step.say then
        -- keep the warning up the whole time it types; the final "Done" message stands on its own
        local hands = job.hands or "HANDS OFF CDU"
        status(step.say:find("^Done") and step.say or (hands .. " - " .. step.say))
        job.i = job.i + 1
        return
    end
    if step.routed then
        if job.aircraft == "fa18c" then step.routed.wpt = hornetSelected() end
        routed = step.routed
        job.i = job.i + 1
        return
    end
    if step.mark ~= nil then
        screenSetFor = step.mark
        job.i = job.i + 1
        return
    end
    if step.param then
        -- Hornet HSI options drawn from cockpit values (1 = on). If one reads 0, stop with the player's fix.
        local params = safe(list_cockpit_params)
        local v = type(params) == "string" and params:match(step.param .. ":%s*\"?(%-?[%d%.]+)")
        if v and tonumber(v) == 0 then status(step.stop); job = nil; return end
        job.i = job.i + 1
        return
    end
    if step.hornetPage then
        -- Read the screen, press at most what is needed, look again after a short wait. Never more than ~3 s.
        step.tries = (step.tries or 0) + 1
        if step.tries > 8 then status("Stopped: put the HSI on the center screen, then press Route again."); job = nil; return end
        local text = hornetScreen()
        local function go(...)
            for i, key in ipairs({ ... }) do
                table.insert(job.steps, job.i + 2 * (i - 1), { mfd = key })
                table.insert(job.steps, job.i + 2 * (i - 1) + 1, { wait = 0.6 })
            end
        end
        if not screenValue(text, "WYPT_Latitude") then          -- only on DATA > WYPT (WYPT_Page_Number is on the HSI too)
            if text:find("\nMDATA\n") then go("PB7")            -- a DATA page: PB10 would be HSI here, so just WYPT
            elseif text:find("\nDATA\n") then go("PB10", "PB7")   -- the main HSI page: DATA, then WYPT
            else status("Stopped: put the HSI on the center screen, then press Route again."); job = nil end   -- SMS, FPAS ...
            return
        end
        if not text:find("\nPRECISE_1_box") then
            if step.precisePressed then status("Stopped: couldn't turn PRECISE on (HSI > DATA > WYPT, PB19). Box it, then press Route again."); job = nil; return end
            step.precisePressed = true
            go("PB19")
            return
        end
        local lat = screenValue(text, "WYPT_Latitude") or ""
        if lat:find('"') then status("Stopped: LAT/LONG is in seconds. Set it to DCML (HSI > DATA > A/C), then press Route again."); job = nil; return end
        job.i = job.i + 1
        return
    end
    if step.verify then
        local text = hornetScreen()
        local function digits(name) local v = screenValue(text, name); return v and tonumber((v:gsub("%D", ""))) end
        local lat, lon = digits("WYPT_Latitude"), digits("WYPT_Longitude")
        local function near(a, b) return a and b and math.abs(a - b) <= 5 end   -- rounding; a lost digit is far bigger
        if near(lat, step.verify.lat) and near(lon, step.verify.lon) then job.i = job.i + 1; return end
        if lat == nil and lon == nil then job.i = job.i + 1; return end   -- can't read the page: don't block the route
        step.retried = (step.retried or 0) + 1
        if step.retried > 2 then status(string.format("Stopped: waypoint %d didn't take after 2 tries. Press Route again.", step.n)); job = nil; return end
        for k = #step.redo, 1, -1 do table.insert(job.steps, job.i, step.redo[k]) end
        table.insert(job.steps, job.i, { key = "CLR" }); table.insert(job.steps, job.i, { key = "CLR" })
        return
    end
    if step.seek then
        -- Hornet Append: step the selected waypoint (PB12 next / PB13 previous) back to the last one the previous
        -- Route wrote, so the new points go right after it. Can't read it, or it won't get there: stop, never guess.
        local now_ = hornetSelected()
        if now_ == nil then status("Stopped: can't read the selected waypoint. Switch the bar to Replace and press Route again."); job = nil; return end
        if math.floor(now_ + 0.5) == step.seek then job.i = job.i + 1; return end
        step.tries = (step.tries or 0) + 1
        if step.tries > 70 then status("Stopped: couldn't get back to waypoint " .. step.seek .. ". Switch the bar to Replace and press Route again."); job = nil; return end
        local key = now_ < step.seek and "PB12" or "PB13"
        table.insert(job.steps, job.i, { wait = 0.8 })   -- let the page show the new number before reading it again
        table.insert(job.steps, job.i, { mfd = key })
        return
    end
    if step.fast then
        job.press, job.gap = step.press or FAST_PRESS, step.gap or FAST_GAP
        job.i = job.i + 1
        return
    end
    if step.wait then
        job.at = now + step.wait
        job.i = job.i + 1
        return
    end
    local ac = job.aircraft or "ch47"
    if aircraft() ~= ac then status("Stopped: the CDU is not available (left the aircraft?)."); job = nil; return end
    if step.knob then
        local kdev = safe(GetDevice, step.knob)
        if kdev then pcall(function() kdev:performClickableAction(3004, step.value) end) end
        job.i = job.i + 1
        return
    end
    local dev = safe(GetDevice, step.mfd and job.mfd or job.device)
    if not dev then status("Stopped: the CDU is not available (left the aircraft?)."); job = nil; return end
    local keys, pageKeys = job.keys or KEY, job.pageKeys or PAGE_KEYS
    local cmd = 3000 + (step.mfd and (job.mfdKeys or MFD_KEY)[step.mfd] or keys[step.key])
    if job.phase == "down" then
        local v = (not step.mfd and job.values and job.values[step.key]) or 1
        pcall(function() dev:performClickableAction(cmd, v) end)
        job.phase = "up"
        job.at = now + (step.hold or job.press or PRESS_TIME)
    else
        pcall(function() dev:performClickableAction(cmd, 0) end)
        job.phase = "down"
        job.at = now + (job.gap or GAP_TIME) + ((step.key and pageKeys[step.key] and not step.nopause) and PAGE_TIME or 0)
        job.i = job.i + 1
    end
end

-- ---------------------------------------------------------------- requests

-- Where the camera is looking. In the F10 map that is the centre of the map (the crosshair).
-- name: optional, typed in the overlay's name box (cleaned to A-Z and 0-9)
local function grab(name)
    local cam = safe(LoGetCameraPosition)
    if not cam or not cam.p then status("Could not read the map position."); return end
    local geo = safe(LoLoCoordinatesToGeoCoordinates, cam.p.x, cam.p.z)
    if not geo or not geo.latitude then status("Could not read the map position."); return end
    local ground = safe(LoGetAltitude, cam.p.x, cam.p.z) or 0
    local list = readPoints()
    if #list >= MAX_POINTS then status("The list is full (" .. MAX_POINTS .. " points)."); return end
    name = cleanName(name)
    list[#list + 1] = { name = name, lat = geo.latitude, lon = geo.longitude, elev = ground * 3.28084 }
    writePoints(list)
    status(string.format("Marked point %d%s. %s, %d ft", #list, name ~= "" and (" " .. name) or "", latLonText(list[#list]), math.floor(ground * 3.28084 + 0.5)))
end

local function handle(word, arg)
    if word == "stop" then
        if job then job = nil; status("Stopped.") end
        return
    end
    if word == "grab" then grab(arg)
    elseif word == "undo" then
        local list = readPoints()
        if #list > 0 then table.remove(list); writePoints(list) end
        status("Removed the last point (" .. #list .. " left).")
    elseif word == "clear" then
        writePoints({})
        status("Point list cleared.")
    elseif word == "route" then startRoute()
    elseif word == "seat" and (arg == "left" or arg == "right") then
        local s = settings(); s.seat = arg; saveSettings(s)
        status("Typing into the " .. arg .. " CDU.")
    elseif word == "mode" and (arg == "add" or arg == "overwrite") then
        local s = settings(); s.mode = arg; saveSettings(s)
        status(arg == "add" and "Route adds new points after the ones already in (same aircraft)." or "Route types your whole list from the first point.")
    end
end

local nextCheck = 0

local function checkRequests()
    if not DIR then return end
    local now = os.clock()
    if now < nextCheck then return end
    nextCheck = now + 0.5
    local req, work = DIR .. "request.txt", DIR .. "request.work"
    -- only try when the file exists (DCS logs every failed rename), then take it first so a request written while
    -- we read it is kept for next time
    if not lfs.attributes(req) then return end
    if not os.rename(req, work) then return end
    local f = io.open(work, "r")
    if not f then return end
    local lines = {}
    for line in f:lines() do lines[#lines + 1] = line end
    f:close()
    os.remove(work)
    for i = 1, math.min(#lines, 20) do
        local word, arg = string.lower(lines[i]):match("^%s*(%a+)%s*(%w*)")
        if word then pcall(handle, word, arg) end
    end
end

local nextSeatCheck = 0

-- Out of the Chinook (dead, spectating, other slot): forget the screen setup, so the next spawn gets it again.
local function forgetOnLeave()
    local now = os.clock()
    if now < nextSeatCheck then return end
    nextSeatCheck = now + 1
    if screenSetFor and not job and not isChinook() then screenSetFor = nil end
end

function M.tick()
    pcall(forgetOnLeave)
    pcall(checkRequests)
    pcall(runJob)
end

-- For the export script's reload: don't swap files mid-job, and hand the memory of the last Route to the new copy.
function M.busy() return job ~= nil end
function M.state() return { routed = routed, screenSetFor = screenSetFor } end
function M.restore(st)
    if type(st) ~= "table" then return end
    routed = st.routed
    screenSetFor = st.screenSetFor
end

function M.stop()
    job = nil
end

return M
