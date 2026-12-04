-- Flight Tools hook: records which mission and map you are flying, and your kill counts for the logbook.
--
-- The export script (Scripts/FlightTools/FlightToolsExport.lua) cannot see the mission name or the map, but a hook can.
-- On every mission load this writes four lines to Scripts/FlightTools/mission.txt and nothing else:
--   name=<mission name>
--   file=<mission file>
--   map=<theatre, e.g. Caucasus or PersianGulf>
--   time=<when it was written>
--
-- Kills: every 2 seconds it writes your own air-to-air and air-to-ground kill totals for this mission to
-- Scripts/FlightTools/kills.txt (aa=, ag=, sim=). Two sources, and the higher count wins:
--   * DCS's own scoreboard for your player (net.get_stat), which also works as a client on someone else's server;
--   * when you are the host (single player or your own server), a small kill listener in the mission, which sees
--     exactly what was destroyed. It only counts; it changes nothing in the mission.
--
-- Security: it only writes those two small files in your own Saved Games folder. It opens no network connection,
-- reads nothing from outside DCS and accepts no commands. Every call is wrapped in pcall so it can never break DCS.

local function clean(value)
    return (tostring(value or ""):gsub("[\r\n]", " "))
end

local function writeMission()
    pcall(function()
        local name, file, map

        pcall(function() name = DCS.getMissionName() end)
        pcall(function() file = DCS.getMissionFilename() end)
        pcall(function()
            local mission = DCS.getCurrentMission()
            if mission and mission.mission then map = mission.mission.theatre end
        end)

        if (not name or name == "") and file then
            name = file:match("([^\\/]+)%.miz$")
        end

        local lfs = require("lfs")
        local f = io.open(lfs.writedir() .. "Scripts\\FlightTools\\mission.txt", "w")
        if not f then return end
        f:write("name=" .. clean(name) .. "\n")
        f:write("file=" .. clean(file) .. "\n")
        f:write("map=" .. clean(map) .. "\n")
        f:write("time=" .. os.time() .. "\n")
        f:close()
    end)
end

-- Kill counting ------------------------------------------------------------------------------------------------

local kills = { sim = 0, aa = 0, ag = 0, written = nil, nextCheck = 0, state = nil }

-- The mission scripting environment (world, Unit, trigger) is the "server" Lua state on the host; some DCS builds
-- name it "mission". We try both and remember the one that answered.
local STATES = { "server", "mission" }

-- Runs inside the mission (host only). Counts kills by player name: air = airplanes and helicopters,
-- ground = ground units, ships and buildings. Returns "aa,ag" for one player.
local MISSION_LISTENER = [[
if not FlightToolsKills then
    FlightToolsKills = {}
    local h = {}
    function h:onEvent(e)
        pcall(function()
            if e.id ~= world.event.S_EVENT_KILL or not e.initiator or not e.target then return end
            local name = e.initiator.getPlayerName and e.initiator:getPlayerName()
            if not name then return end
            local air = false
            pcall(function()
                if Object.getCategory(e.target) == Object.Category.UNIT then
                    local cat = e.target:getDesc().category
                    air = (cat == Unit.Category.AIRPLANE or cat == Unit.Category.HELICOPTER)
                end
            end)
            local k = FlightToolsKills[name] or { aa = 0, ag = 0 }
            if air then
                k.aa = k.aa + 1
            else
                k.ag = k.ag + 1
            end
            FlightToolsKills[name] = k
        end)
    end
    world.addEventHandler(h)
end
return "ok"
]]

local function isHost()
    local ok, r = pcall(function()
        if not DCS.isMultiplayer() then return true end
        return DCS.isServer()
    end)
    return ok and r
end

local function startKills()
    kills.sim = os.time()
    kills.aa, kills.ag, kills.written = 0, 0, nil
    kills.nextCheck = 0
    kills.state = nil
    if isHost() then
        for _, st in ipairs(STATES) do
            local ok, r = pcall(net.dostring_in, st, MISSION_LISTENER)
            if ok and r == "ok" then kills.state = st; break end
        end
    end
end

local function statTotals()
    local aa, ag = 0, 0
    pcall(function()
        local id = net.get_my_player_id()
        aa = tonumber(net.get_stat(id, net.PS_PLANE)) or 0
        ag = (tonumber(net.get_stat(id, net.PS_CAR)) or 0) + (tonumber(net.get_stat(id, net.PS_SHIP)) or 0)
    end)
    return aa, ag
end

local function listenerTotals()
    if not kills.state then return 0, 0 end
    local aa, ag = 0, 0
    pcall(function()
        local name = net.get_player_info(net.get_my_player_id(), "name") or ""
        -- %q makes the name a safe Lua string literal, whatever characters it has.
        local code = string.format("local k = FlightToolsKills and FlightToolsKills[%q]; return k and (k.aa .. ',' .. k.ag) or '0,0'", name)
        local r = net.dostring_in(kills.state, code) or ""
        local a, g = r:match("^(%d+),(%d+)$")
        aa, ag = tonumber(a) or 0, tonumber(g) or 0
    end)
    return aa, ag
end

local function writeKills()
    pcall(function()
        local line = "aa=" .. kills.aa .. "\nag=" .. kills.ag .. "\nsim=" .. kills.sim .. "\n"
        if line == kills.written then return end
        local lfs = require("lfs")
        local f = io.open(lfs.writedir() .. "Scripts\\FlightTools\\kills.txt", "w")
        if not f then return end
        f:write(line)
        f:close()
        kills.written = line
    end)
end

local function checkKills()
    local now = os.clock()
    if now < kills.nextCheck then return end
    kills.nextCheck = now + 2
    local sa, sg = statTotals()
    local la, lg = listenerTotals()
    -- totals only ever go up within a mission
    kills.aa = math.max(kills.aa, sa, la)
    kills.ag = math.max(kills.ag, sg, lg)
    writeKills()
end

local callbacks = {}

function callbacks.onMissionLoadEnd()
    writeMission()
end

function callbacks.onSimulationStart()
    writeMission()
    startKills()
    writeKills()
end

function callbacks.onSimulationFrame()
    pcall(checkKills)
end

pcall(function() DCS.setUserCallbacks(callbacks) end)
