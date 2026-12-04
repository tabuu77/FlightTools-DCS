-- Flight Tools export script.
-- Loaded from Saved Games\DCS\Scripts\Export.lua by one line:
--   pcall(function() local lfs=require('lfs');dofile(lfs.writedir()..'Scripts/FlightTools/FlightToolsExport.lua'); end)
--
-- Security rules this file follows:
--   * Send only. It opens one UDP socket, sends to 127.0.0.1, and never reads from it.
--   * The CH-47F waypoint loader it loads reads only its own small request file (fixed words, never run as code).
--   * Every call is wrapped in pcall, so an error here can never break DCS or other export scripts.
--   * It chains the export functions that were already defined (SRS, TheWay, ...) instead of replacing them.

local WH = {
    host = "127.0.0.1",   -- localhost only, never change this to a network address
    port = 47820,
    interval = 0.1,       -- seconds between telemetry packets (10 per second)
    version = 1,
}

local socket_ok, socket = pcall(require, "socket")
local udp = nil
local nextSend = 0

-- Minimal JSON encoder so we need no outside libraries.
local function esc(s)
    return (tostring(s):gsub('[%c"\\]', function(c)
        if c == '"' then return '\\"' end
        if c == '\\' then return '\\\\' end
        return string.format("\\u%04x", c:byte())
    end))
end

local function enc(v)
    local t = type(v)
    if t == "nil" then return "null" end
    if t == "boolean" then return v and "true" or "false" end
    if t == "number" then
        if v ~= v or v == math.huge or v == -math.huge then return "null" end
        return string.format("%.6g", v)
    end
    if t == "string" then return '"' .. esc(v) .. '"' end
    if t == "table" then
        local n = #v
        if n > 0 then
            local parts = {}
            for i = 1, n do parts[i] = enc(v[i]) end
            return "[" .. table.concat(parts, ",") .. "]"
        end
        local parts = {}
        for k, val in pairs(v) do
            if type(val) ~= "function" and type(val) ~= "userdata" then
                parts[#parts + 1] = '"' .. esc(k) .. '":' .. enc(val)
            end
        end
        return "{" .. table.concat(parts, ",") .. "}"
    end
    return "null"
end

local function send(msg)
    if not udp then return end
    msg.v = WH.version
    pcall(function() udp:sendto(enc(msg), WH.host, WH.port) end)
end

local function safe(f, ...)
    local ok, r = pcall(f, ...)
    if ok then return r end
    return nil
end

local function telemetry(t)
    local self = safe(LoGetSelfData)
    if not self then return nil end
    local pos = self.LatLongAlt or {}
    local g = safe(LoGetAccelerationUnits) or {}
    local mech = safe(LoGetMechInfo) or {}
    local eng = safe(LoGetEngineInfo) or {}
    local gear = mech.gear and mech.gear.value or nil
    return {
        k = "tel",
        t = t,
        ac = self.Name,
        lat = pos.Lat, lon = pos.Long, alt = pos.Alt,
        hdg = self.Heading, pit = self.Pitch, bnk = self.Bank,
        ias = safe(LoGetIndicatedAirSpeed),
        tas = safe(LoGetTrueAirSpeed),
        agl = safe(LoGetAltitudeAboveGroundLevel),
        vs = safe(LoGetVerticalVelocity),
        gx = g.x, gy = g.y, gz = g.z,
        gear = gear,
        fuel = eng.fuel_internal, fuelx = eng.fuel_external,
        rpm = eng.RPM and eng.RPM.left or nil,
    }
end

-- Mission name and map. The Hooks script (Scripts/Hooks/FlightToolsHook.lua) writes them to a small text file when a
-- mission loads, because the export environment cannot see them itself. We only ever read that file here.
local function missionPath()
    local ok, lfs = pcall(require, "lfs")
    if not ok or not lfs then return nil end
    return lfs.writedir() .. "Scripts\\FlightTools\\mission.txt"
end

local function readMission()
    local path = missionPath()
    if not path then return nil end
    local f = io.open(path, "r")
    if not f then return nil end
    local text = f:read("*a") or ""
    f:close()
    local m = {}
    for k, v in string.gmatch(text, "(%w+)=([^\r\n]*)") do m[k] = v end
    -- ignore a file left behind by an old session (older than 6 hours)
    local written = tonumber(m.time)
    if written and os.time() - written > 6 * 3600 then return nil end
    if (m.name and m.name ~= "") or (m.map and m.map ~= "") then return m end
    return nil
end

local function clearMission()
    local path = missionPath()
    if not path then return end
    local f = io.open(path, "w")
    if f then f:write(""); f:close() end
end

-- Kill totals for this mission, written by the Hooks script every couple of seconds (aa=, ag=, sim=).
-- We only read the file and pass the numbers on; the app adds the increases to the sortie in progress.
local kills = { checkAt = 0, last = nil, startedAt = 0 }

local function killsPath()
    local ok, lfs = pcall(require, "lfs")
    if not ok or not lfs then return nil end
    return lfs.writedir() .. "Scripts\\FlightTools\\kills.txt"
end

local function readKills()
    local path = killsPath()
    if not path then return nil end
    local f = io.open(path, "r")
    if not f then return nil end
    local text = f:read("*a") or ""
    f:close()
    local aa, ag, sim = tonumber(text:match("aa=(%d+)")), tonumber(text:match("ag=(%d+)")), tonumber(text:match("sim=(%d+)"))
    if not aa or not ag or not sim then return nil end
    -- a file left over from an earlier session (DCS crashed before it could be cleared) is ignored
    if sim < kills.startedAt - 300 then return nil end
    return aa, ag, sim, text
end

local function clearKills()
    local path = killsPath()
    if not path then return end
    local f = io.open(path, "w")
    if f then f:write(""); f:close() end
end

-- CH-47F waypoint loader (FlightToolsWaypoints.lua). It reads its own request file and presses CDU keys; see that file.
-- When Flight Tools puts a newer copy of that same file in place, it is loaded again within a few seconds (only
-- between jobs; a copy that fails to load is ignored and the old one keeps running), so no rejoin is needed.
local waypoints = nil
local waypointsPath, waypointsStamp, waypointsCheckAt = nil, nil, 0
local function loadWaypoints()
    local lfs = require("lfs")
    waypointsPath = waypointsPath or (lfs.writedir() .. "Scripts/FlightTools/FlightToolsWaypoints.lua")
    local stamp = lfs.attributes(waypointsPath, "modification")
    if waypoints and stamp == waypointsStamp then return end
    if waypoints and waypoints.busy and waypoints.busy() then return end
    local ok, mod = pcall(dofile, waypointsPath)
    if ok and type(mod) == "table" and type(mod.tick) == "function" then
        if waypoints and waypoints.state and mod.restore then pcall(mod.restore, waypoints.state()) end
        waypoints = mod
    end
    waypointsStamp = stamp     -- a broken copy is not retried until it changes again
end
pcall(loadWaypoints)

local function reloadWaypoints()
    local now = os.clock()
    if now < waypointsCheckAt then return end
    waypointsCheckAt = now + 3
    loadWaypoints()
end

local missionSent = false
local missionCheckAt = 0

-- Frame timing for the Performance tab. LuaExportAfterNextFrame runs once per DCS frame, so the wall-clock gap between
-- two calls is the frame time. os.clock is a wall clock here (DCS's Lua runtime), with sub-millisecond resolution.
-- Once a second we send the frame rate, the average, the 95th percentile and the worst frame of that second.
local perf = { last = nil, from = nil, n = 0, sum = 0, max = 0, times = {} }

local function perfReset(now)
    perf.from = now
    perf.n, perf.sum, perf.max = 0, 0, 0
    perf.times = {}
end

local function perfFrame()
    local now = os.clock()
    local last = perf.last
    perf.last = now
    if not last then perfReset(now); return end
    local dt = now - last
    -- a gap over 2 s is a loading screen or a stall in the debugger, not a frame worth averaging
    if dt <= 0 or dt > 2 then perfReset(now); return end
    perf.n = perf.n + 1
    perf.sum = perf.sum + dt
    if dt > perf.max then perf.max = dt end
    if perf.n <= 1000 then perf.times[perf.n] = dt end
    local span = now - perf.from
    if span >= 1 then
        table.sort(perf.times)
        local p95 = perf.times[math.max(1, math.ceil(#perf.times * 0.95))] or perf.max
        send({ k = "perf", t = safe(LoGetModelTime), fps = perf.n / span, ms = perf.sum / perf.n * 1000,
               p95 = p95 * 1000, max = perf.max * 1000 })
        perfReset(now)
    end
end

local prev = {
    start = LuaExportStart,
    after = LuaExportAfterNextFrame,
    stop = LuaExportStop,
}

LuaExportStart = function()
    if prev.start then pcall(prev.start) end
    pcall(function()
        if socket_ok and socket then
            udp = socket.udp()
            udp:settimeout(0)
        end
        nextSend = 0
        perf.last = nil
        local m = readMission()
        missionSent = m ~= nil
        missionCheckAt = 0
        kills.startedAt, kills.checkAt, kills.last = os.time(), 0, nil
        send({ k = "start", t = safe(LoGetModelTime), pilot = safe(LoGetPilotName), mission = safe(function() return LoGetMissionStartTime() end),
               mn = m and m.name, map = m and m.map, mf = m and m.file })
    end)
end

LuaExportAfterNextFrame = function()
    if prev.after then pcall(prev.after) end
    pcall(perfFrame)
    pcall(reloadWaypoints)
    if waypoints then pcall(waypoints.tick) end
    pcall(function()
        local t = LoGetModelTime()
        if t and t >= nextSend then
            nextSend = t + WH.interval
            local msg = telemetry(t)
            if msg then send(msg) end
        end
        -- the hook can finish writing after the export starts, so keep looking every 5 s until we have it
        if t and not missionSent and t >= missionCheckAt then
            missionCheckAt = t + 5
            local m = readMission()
            if m then
                missionSent = true
                send({ k = "mission", t = t, mn = m.name, map = m.map, mf = m.file })
            end
        end
        if t and t >= kills.checkAt then
            kills.checkAt = t + 2
            local aa, ag, sim, text = readKills()
            if aa and text ~= kills.last then
                kills.last = text
                send({ k = "kills", t = t, aa = aa, ag = ag, sim = sim })
            end
        end
    end)
end

LuaExportStop = function()
    pcall(function()
        if waypoints then waypoints.stop() end
        send({ k = "stop", t = safe(LoGetModelTime) })
        if udp then udp:close() end
        udp = nil
        clearMission()
        clearKills()
    end)
    if prev.stop then pcall(prev.stop) end
end
