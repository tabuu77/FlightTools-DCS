-- Flight Tools waypoint overlay (in-game, works in VR and on a flat screen).
--
-- A thin bar of buttons drawn by DCS itself: Grab, Undo, Clear, Route, Dot, Stop and the CDU seat switch, with one
-- status line. Drag the green square at its top left to move it. Show or hide it with the hotkey (Ctrl+Shift+W unless changed in Flight Tools). While it is shown, a small
-- dot marks the middle of the screen: on the F10 map that is the spot Grab picks. The Dot button turns the dot off.
--
-- This file only draws the bar and writes one-word requests to Scripts/FlightTools/waypoints/request.txt. The export
-- script (FlightToolsWaypoints.lua) does the work, because only it can press cockpit keys.
--
-- Security: no network, no commands from outside. It reads and writes only small files in
-- Saved Games/DCS/Scripts/FlightTools/waypoints. Everything runs inside pcall so it can never break DCS.

local function loadOverlay()
    package.path = package.path .. ";.\\Scripts\\?.lua;.\\Scripts\\UI\\?.lua;"

    local lfs = require("lfs")
    local DialogLoader = require("DialogLoader")
    local dxgui = require("dxgui")
    local Skin = require("Skin")

    local BASE = lfs.writedir() .. "Scripts\\FlightTools\\"
    local DIR = BASE .. "waypoints\\"

    local window, crosshair, hiddenSkin, normalSkin = nil, nil, nil, nil
    local shown = false
    local nextPoll = 0
    local confirmUntil = 0
    local seat = "right"
    local mode = "add"          -- Route in the air: "add" (only new points) or "overwrite" (whole list)
    local hotkey = "Ctrl+Shift+w"
    local autoShow = false
    local dotOn = true          -- the white aiming dot; switched with the Dot button, remembered in dot.txt

    local function log(msg) pcall(function() net.log("[FlightTools waypoints] " .. tostring(msg)) end) end

    local function readFile(path)
        local f = io.open(path, "r")
        if not f then return nil end
        local t = f:read("*a")
        f:close()
        return t
    end

    -- overlay.txt is written by the Flight Tools app: show=1 (pop up in a Chinook, A-10C II or F-16C), hotkey=...
    local function readOptions()
        local text = readFile(DIR .. "overlay.txt") or ""
        for k, v in string.gmatch(text, "(%w+)=([^\r\n]*)") do
            if k == "show" then autoShow = v == "1" end
            -- only letters, digits and + in a hotkey, e.g. Ctrl+Shift+w
            if k == "hotkey" and v:match("^[%w%+]+$") and #v <= 32 then hotkey = v end
        end
        local s = readFile(DIR .. "settings.txt") or ""
        local st = s:match("seat=(%a+)")
        if st == "left" or st == "right" then seat = st end
        local md = s:match("mode=(%a+)")
        if md == "add" or md == "overwrite" then mode = md end
    end

    local function request(word)
        pcall(function() lfs.mkdir(BASE) end)
        pcall(function() lfs.mkdir(DIR) end)
        local f = io.open(DIR .. "request.txt", "a")
        if f then f:write(word .. "\n"); f:close() end
    end

    local function setStatus(text)
        if window and window.StatusText then window.StatusText:setText(text) end
    end

    local function pointCount()
        local text = readFile(DIR .. "points.txt") or ""
        local n = 0
        for _ in text:gmatch("[^\r\n]+") do n = n + 1 end
        return n
    end

    local function poll()
        if not shown then return end
        local now = os.clock()
        if now < nextPoll then return end
        nextPoll = now + 0.5
        local text = readFile(DIR .. "status.txt")
        local line = text and text:match("^%d+\n([^\r\n]*)") or "Ready."
        if confirmUntil > 0 and now > confirmUntil then confirmUntil = 0 end
        if confirmUntil == 0 then setStatus(string.format("%d pts | %s", pointCount(), line)) end
    end

    -- Which aircraft the bar is set up for: "ch47", "a10c2" or nil. The words and buttons follow it.
    local kind = nil
    local function seatText()
        local what = kind == "oh58d" and "MFD" or "CDU"
        return (seat == "left" and "L " or "R ") .. what
    end

    local function children(visible)
        for _, name in ipairs({ "MoveHandle", "GrabButton", "UndoButton", "ClearButton", "RouteButton", "StopButton", "SeatButton", "DotButton", "ModeButton", "NameBox", "StatusText" }) do
            -- the seat switch is for the Chinook's two CDUs and the Kiowa's two MFDs only
            if window[name] then window[name]:setVisible(visible and not (name == "SeatButton" and kind ~= "ch47" and kind ~= "oh58d" and kind ~= nil)
                                                       and not (name == "ModeButton" and kind == "c130j")) end   -- C-130J: always a new route
        end
    end

    local ROUTE_TIP = {
        ch47 = "Erase the flight plan and enter your points as the new one. Press twice to confirm.",
        a10c2 = "Add your points as new mission waypoints (the flight plan is not touched). Press twice to confirm.",
        f16c = "Write your points over steerpoints 1, 2, 3 ... (up to 25). Want home in it? Mark it first. Press twice to confirm.",
        fa18c = "Write your points over the waypoints after your selected one (have the HSI on the center screen; Route turns PRECISE on by itself). Want home in it? Mark it first. Press twice to confirm.",
        f15e = "Write your points over steerpoints 1A, 2A ... (your seat's UFC; ends steering to 1A). Want home in it? Mark it first. Press twice to confirm.",
        oh58d = "Write your points over waypoints 1W, 2W ... (names: letters after the number, e.g. 1HOME). Grid entry must be UTM on the NEW WPT page. Want home in it? Mark it first. Press twice to confirm.",
        c130j = "Erase the flight plan, save your points as custom waypoints (names up to 5, or WP1, WP2 ...) and make them the new route. Press twice to confirm.",
        ah64 = "Replace waypoints W01, W02 ... with your points (hazards and control measures are kept). Want home in it? Mark it first. Press twice to confirm.",
    }

    local function applyKind(k)
        kind = k
        if not window then return end
        pcall(function() window.RouteButton:setTooltipText(ROUTE_TIP[k] or "Type your points into the CDU. Press twice to confirm.") end)
        -- order (user 2026-12-04): Mark, Dot, Undo, Clear, Route, Stop, Append, then the seat switch (Chinook, Kiowa).
        pcall(function() window.SeatButton:setText(seatText()) end)
        if shown then children(true) end
    end

    -- DCS destroys a window that is hidden with setVisible(false), so hiding means: empty skin, children hidden,
    -- no mouse cursor (the same way the Scratchpad mod does it).
    local function show()
        if not window then return end
        window:setSkin(normalSkin)
        children(true)
        window:setHasCursor(true)
        if crosshair then crosshair:setVisible(dotOn) end
        shown = true
        nextPoll = 0
    end

    local function hide()
        if not window then return end
        window:setSkin(hiddenSkin)
        children(false)
        window:setHasCursor(false)
        if crosshair then crosshair:setVisible(false) end
        shown = false
    end


    local function create()
        readOptions()
        local sw, sh = dxgui.GetScreenSize()

        crosshair = DialogLoader.spawnDialogFromFile(BASE .. "WaypointsCrosshair.dlg")
        crosshair:setBounds(math.floor(sw / 2 - 4), math.floor(sh / 2 - 4), 8, 8)
        crosshair:setVisible(false)

        window = DialogLoader.spawnDialogFromFile(BASE .. "WaypointsOverlay.dlg")
        normalSkin = window:getSkin()
        hiddenSkin = Skin.windowSkinChatMin()
        -- top centre the first time; after that wherever you dragged it (saved in position.txt)
        local w, h = 560, 46
        local x, y = math.floor((sw - w) / 2), 8
        local saved = readFile(DIR .. "position.txt") or ""
        local px, py = saved:match("^(%-?%d+),(%-?%d+)")
        px, py = tonumber(px), tonumber(py)
        if px and py then
            x = math.max(0, math.min(px, sw - w))
            y = math.max(0, math.min(py, sh - h))
        end
        window:setBounds(x, y, w, h)
        window:setVisible(true)

        -- The window is draggable (DCS moves it when you drag a spot that is not a button, like the green square).
        -- Remember where it ends up.
        local function savePosition()
            local bx, by = window:getBounds()
            pcall(function() lfs.mkdir(BASE) end)
            pcall(function() lfs.mkdir(DIR) end)
            local f = io.open(DIR .. "position.txt", "w")
            if f then f:write(string.format("%d,%d\n", bx, by)); f:close() end
        end
        pcall(function() window:addPositionCallback(function() pcall(savePosition) end) end)

        -- Drag by the green square. A DCS window only drags by its header, and this bar has none, so the square does
        -- it by hand (the way DCS's own ViewportEditor.lua moves a widget): mouse down grabs, move follows, up saves.
        -- The callbacks may give window coordinates (they move with the bar) or screen coordinates; both are handled.
        local drag = nil
        local function clampMove(nx, ny)
            local cw, ch = select(3, window:getBounds())
            nx = math.max(0, math.min(nx, sw - cw))
            ny = math.max(0, math.min(ny, sh - ch))
            window:setPosition(math.floor(nx), math.floor(ny))
        end
        pcall(function()
            window.MoveHandle:addMouseDownCallback(function(self, mx, my, button)
                if button ~= 1 then return end
                local wx, wy = window:getBounds()
                -- a click on the square at window coordinates is within about 30 px of the corner
                local localFrame = mx < 40 and my < 40 and (wx > 40 or wy > 40)
                drag = { mx = mx, my = my, wx = wx, wy = wy, localFrame = localFrame }
                pcall(function() self:captureMouse() end)
                return true
            end)
            window.MoveHandle:addMouseMoveCallback(function(self, mx, my)
                if not drag then return end
                if drag.localFrame then
                    local cx, cy = window:getBounds()
                    clampMove(cx + mx - drag.mx, cy + my - drag.my)
                else
                    clampMove(drag.wx + mx - drag.mx, drag.wy + my - drag.my)
                end
            end)
            window.MoveHandle:addMouseUpCallback(function(self, mx, my, button)
                if not drag then return end
                drag = nil
                pcall(function() self:releaseMouse() end)
                pcall(savePosition)
            end)
        end)

        -- Grab takes the name typed in the name box (optional), then empties the box for the next point.
        window.GrabButton:addMouseUpCallback(function()
            local name = ""
            if window.NameBox then
                name = string.upper(window.NameBox:getText() or ""):gsub("[^A-Z0-9]", ""):sub(1, 12)
                window.NameBox:setText("")
            end
            request(name ~= "" and ("grab " .. name) or "grab")
            nextPoll = os.clock() + 0.6
        end)
        window.UndoButton:addMouseUpCallback(function() request("undo"); nextPoll = os.clock() + 0.6 end)
        window.ClearButton:addMouseUpCallback(function() request("clear"); nextPoll = os.clock() + 0.6 end)
        window.RouteButton:addMouseUpCallback(function()
            if confirmUntil > os.clock() then
                confirmUntil = 0
                -- Research for automatic seat detection: write the player's multiplayer slot to dcs.log on each Route
                -- (SRS reads the seat from a "_2"-style suffix). Logging only; the R/L switch still picks the seat.
                pcall(function()
                    local slot = net.get_player_info(net.get_my_player_id(), "slot")
                    log("Route: aircraft " .. tostring(kind) .. ", slot " .. tostring(slot) .. ", switch " .. tostring(seat))
                end)
                request("route")
            else
                confirmUntil = os.clock() + 5
                setStatus(mode == "add" and kind ~= nil and kind ~= "c130j" and "Append: only points that aren't in yet are typed, after the others (a new aircraft gets them all). Press Route again within 5 s."
                       or kind == "a10c2" and "Add the points as new waypoints? Press Route again within 5 s."
                       or kind == "f16c" and "Overwrite steerpoints from 1? Press Route again within 5 s."
                       or kind == "fa18c" and "HSI on the center screen? Overwrite from the waypoint after your selected one? Press Route again within 5 s."
                       or kind == "f15e" and "Overwrite steerpoints from 1A? Press Route again within 5 s."
                       or kind == "oh58d" and "Overwrite waypoints from 1W? Press Route again within 5 s."
                       or kind == "c130j" and "Replace route 1, starting from where you are? Press Route again within 5 s."
                       or kind == "ah64" and "Replace waypoints from W01? Press Route again within 5 s."
                       or "Replace your flight plan? Press Route again within 5 s.")
            end
        end)
        window.StopButton:addMouseUpCallback(function() request("stop"); confirmUntil = 0 end)
        local function modeText() return mode == "add" and "Append" or "Replace" end
        window.ModeButton:setText(modeText())
        window.ModeButton:addMouseUpCallback(function()
            mode = mode == "add" and "overwrite" or "add"
            window.ModeButton:setText(modeText())
            request("mode " .. mode)
        end)
        window.SeatButton:setText(seatText())
        window.SeatButton:addMouseUpCallback(function()
            seat = seat == "left" and "right" or "left"
            window.SeatButton:setText(seatText())
            request("seat " .. seat)
        end)

        dotOn = (readFile(DIR .. "dot.txt") or "1"):sub(1, 1) ~= "0"
        local function dotText() return dotOn and "Dot" or "No dot" end
        window.DotButton:setText(dotText())
        window.DotButton:addMouseUpCallback(function()
            dotOn = not dotOn
            window.DotButton:setText(dotText())
            if crosshair then crosshair:setVisible(dotOn and shown) end
            pcall(function()
                lfs.mkdir(BASE); lfs.mkdir(DIR)
                local f = io.open(DIR .. "dot.txt", "w")
                if f then f:write(dotOn and "1\n" or "0\n"); f:close() end
            end)
        end)

        window:addHotKeyCallback(hotkey, function() if shown then hide() else show() end end)
        hide()
        log("overlay ready, hotkey " .. hotkey)
    end

    local function aircraftKind()
        local t = nil
        pcall(function() t = DCS.getPlayerUnitType() end)
        if type(t) ~= "string" then return nil end
        if t:find("CH%-47") then return "ch47" end
        if t == "A-10C_2" or t == "A-10C" then return "a10c2" end
        if t:find("^F%-16C") then return "f16c" end
        if t:find("^AH%-64D") then return "ah64" end
        if t:find("^FA%-18C") then return "fa18c" end
        if t:find("^F%-15E") then return "f15e" end
        if t:find("^C%-130J") then return "c130j" end
        if t == "OH58D" then return "oh58d" end
        return nil
    end

    -- Pop up by itself (if switched on in Flight Tools) once you are in a Chinook, A-10C II or F-16C. In multiplayer you pick the slot
    -- after the mission starts, so keep checking once a second.
    local wasChinook = false
    local nextTypeCheck = 0

    local function autoPopUp()
        local now = os.clock()
        if now < nextTypeCheck then return end
        nextTypeCheck = now + 1
        local k = aircraftKind()
        if k ~= kind and k ~= nil then applyKind(k) end
        local chinook = k ~= nil
        if chinook and not wasChinook and autoShow and not shown then show() end
        wasChinook = chinook
    end

    local handler = {}

    function handler.onSimulationFrame()
        if not window then
            local ok, err = pcall(create)
            if not ok then log("could not create the overlay: " .. tostring(err)); handler.onSimulationFrame = function() end; return end
        end
        pcall(autoPopUp)
        pcall(poll)
    end

    function handler.onSimulationStart()
        pcall(readOptions)
        wasChinook = false
    end

    function handler.onSimulationStop()
        if window then pcall(hide) end
    end

    DCS.setUserCallbacks(handler)
end

local ok, err = pcall(loadOverlay)
if not ok then pcall(function() net.log("[FlightTools waypoints] failed to load: " .. tostring(err)) end) end
