-- Run from repository root: lua tests/track_geometry_test.lua
-- The CSP interface is mocked; install in AC to verify real spline data.
local opened, published, output = 0, false, nil
local speed = 0
local calls = 0
local logs = {}
local hasSpline = true
local side = { x = 4, y = 8 }
local length = 4.2
ac = {
    getCar = function() return { speedKmh = speed } end,
    hasTrackSpline = function() return hasSpline end,
    getSim = function() return { trackLengthM = length } end,
    getTrackID = function() return "test_track" end,
    getTrackLayout = function() return "gp" end,
    log = function(message) logs[#logs + 1] = message end,
    trackProgressToWorldCoordinate = function(p) calls = calls + 1; return { x = p * 10, y = 0, z = p * 20 } end,
    getTrackAISplineSides = function() return side end
}

local originalOpen, originalRename, originalRemove = io.open, os.rename, os.remove
io.open = function(path, mode)
    if mode == "r" then return nil end
    assert(mode == "w" and path:match("%.csv%.tmp$"))
    opened = opened + 1
    return {
        write = function(_, content, ending) output = content .. ending; return true end,
        close = function() return true end
    }
end
os.rename = function(from, to)
    assert(from == to .. ".tmp")
    assert(to:match("/track_geometry_test_track_gp_%d+_%d+%.csv$") or to:match("_s%d+_track_geometry%.csv$"))
    published = true
    return true
end
os.remove = function() return true end

local exporter = dofile("src/track_geometry.lua")
local ok, message = pcall(exporter.export, "telemetry")
assert(ok, message)
assert(message:find("Exported 5 points", 1, true))
assert(message:find("12.00", 1, true))
assert(published)
assert(output:match("^progress,x,y,z,side_x_m,side_y_m\n"))
local rows = {}
for row in output:gmatch("[^\n]+") do rows[#rows + 1] = row end
assert(#rows == 6)
assert(rows[2] == "0.000000000,0.000,0.000,0.000,4.000,8.000")
assert(rows[6] == "0.800000000,8.000,0.000,16.000,4.000,8.000")

speed = 30
assert(not pcall(exporter.export, "telemetry"))
speed = 0
hasSpline = false
assert(not pcall(exporter.export, "telemetry"))
hasSpline = true
side = { x = 0/0, y = 8 }
assert(not pcall(exporter.export, "telemetry"))
length = 0
assert(not pcall(exporter.export, "telemetry"))
assert(opened == 1, "Failed validation must not open a file")

length = 4.2
side = { x = -1, y = 8 }
local suspiciousResult = exporter.export("telemetry")
assert(suspiciousResult:find("5 suspicious samples", 1, true))
assert(output:find(",-1.000,8.000", 1, true))

-- Automatic capture is incremental and publishes just once per session.
length = 130.2
side = { x = 4, y = 8 }
local path = "telemetry/session_s0_track_geometry.csv"
local before = calls
exporter.updateSession(path, false)
assert(calls == before)
hasSpline = false
exporter.updateSession(path, true)
assert(calls == before)
hasSpline = true
exporter.updateSession(path, true)
assert(calls == before + 64 and opened == 2)
exporter.updateSession(path, true)
assert(calls == before + 128 and opened == 2)
exporter.updateSession(path, true)
assert(calls == before + 131 and opened == 3)
exporter.updateSession(path, true)
assert(calls == before + 131 and opened == 3)
path = "telemetry/session_s1_track_geometry.csv"
exporter.updateSession(path, true)
exporter.updateSession(path, false)
assert(opened == 3)
exporter.updateSession(path, true)
exporter.updateSession(path, true)
exporter.updateSession(path, true)
assert(opened == 4)
-- Failure must not break recording or repeatedly log every frame.
path = "telemetry/session_s2_track_geometry.csv"
side = { x = 0/0, y = 8 }
local previousLogs = #logs
exporter.updateSession(path, true)
exporter.updateSession(path, true)
assert(#logs == previousLogs + 1 and opened == 4)
assert(loadfile("src/ACInputTrace.lua"))
assert(loadfile("src/telemetry.lua"))
assert(loadfile("src/settings.lua"))

io.open, os.rename, os.remove = originalOpen, originalRename, originalRemove
print("Track geometry tests passed")
