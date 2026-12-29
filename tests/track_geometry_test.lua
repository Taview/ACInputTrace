-- Run from repository root: lua tests/track_geometry_test.lua
-- The CSP interface is mocked; install in AC to verify real spline data.
local opened, published, output = 0, false, nil
local speed = 0
local hasSpline = true
local side = { x = 4, y = 8 }
local length = 4.2
ac = {
    getCar = function() return { speedKmh = speed } end,
    hasTrackSpline = function() return hasSpline end,
    getSim = function() return { trackLengthM = length } end,
    getTrackID = function() return "test_track" end,
    getTrackLayout = function() return "gp" end,
    trackProgressToWorldCoordinate = function(p) return { x = p * 10, y = 0, z = p * 20 } end,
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
    assert(to:match("/track_geometry_test_track_gp_%d+_%d+%.csv$"))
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

io.open, os.rename, os.remove = originalOpen, originalRename, originalRemove
print("Track geometry tests passed")
