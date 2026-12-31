-- Run from repository root: lua tests/track_sections_test.lua
-- CSP and filesystem calls are mocked; verify real CSP paths in game.
package.path = "src/?.lua;" .. package.path
local track, layout = "test-track", "gp"
local root = "C:/Simulator Root"
local destination = "telemetry/session_s0_track_sections.ini"
local defaultSource = root .. "/content/tracks/test-track/data/sections.ini"
local layoutSource = root .. "/content/tracks/test-track/gp/data/sections.ini"
local contents = "\239\187\191[SECTION_0]\r\nIN=0.950\r\nOUT=0.010\r\nTEXT=Example \195\169\r\n"
local files, reads, logs, failure = {}, {}, {}, nil
local sim = {isPaused=false, currentSessionIndex=0, trackLengthM=1000}
local recording = false
ac = {
    getTrackID = function() return track end,
    getTrackLayout = function() return layout end,
    getFolder = function(id) assert(id == 1); return root end,
    FolderID = {Root = 1},
    getCarID = function() return "car" end,
    getSim = function() return sim end,
    log = function(message) logs[#logs+1] = message end
}
package.loaded.settings = {
    recording = function() return recording end,
    retention = function() return 0 end
}

local originalOpen, originalRename, originalRemove = io.open, os.rename, os.remove
io.open = function(path, mode)
    if mode == "rb" then
        reads[path] = (reads[path] or 0) + 1
        if files[path] == nil then return nil, "missing" end
        return {
            read = function(_, format)
                assert(format == "*a")
                if failure == "read" then return nil, "read error" end
                return files[path]
            end,
            close = function()
                if failure == "inputClose" then return nil, "close error" end
                return true
            end
        }
    end
    assert(path:match("%.tmp$"))
    assert(mode == "wb" or (mode == "w" and path:match("_session%.csv%.tmp$")))
    if mode == "wb" and failure == "open" then return nil, "open error" end
    if mode == "w" and failure == "metadata" then return nil, "metadata error" end
    files[path] = ""
    return {
        write = function(_, ...)
            files[path] = table.concat({...})
            if failure == "write" then return nil, "write error" end
            return true
        end,
        close = function()
            if failure == "outputClose" then return nil, "close error" end
            return true
        end
    }
end
os.rename = function(from, to)
    assert(from == to .. ".tmp")
    if failure == "rename" then return nil, "rename error" end
    assert(files[from] ~= nil)
    files[to], files[from] = files[from], nil
    return true
end
os.remove = function(path) files[path] = nil; return true end

local exporter = require("track_sections")

files[defaultSource], files[layoutSource] = "default", contents
assert(exporter.export(destination):find("exported", 1, true))
assert(files[destination] == contents)
assert(files[destination .. ".tmp"] == nil and reads[defaultSource] == nil)
files[layoutSource] = "changed"
assert(exporter.export(destination):find("already exported", 1, true))
assert(files[destination] == contents)

files[destination], files[layoutSource] = nil, nil
assert(exporter.export(destination):find("unavailable", 1, true))
assert(files[destination] == nil and reads[defaultSource] == nil)
layout = ""
exporter.export(destination)
assert(files[destination] == "default")
files[destination] = nil
layout = nil
exporter.export(destination)
assert(files[destination] == "default")

files[destination] = nil
layout = "../gp"
local originalLayout = ac.getTrackLayout
assert(exporter.export(destination):find("Invalid", 1, true))
assert(files[destination] == nil)
ac.getTrackLayout = nil
assert(exporter.export(destination):find("unavailable", 1, true))
assert(files[destination] == nil)
ac.getTrackLayout = originalLayout
layout = "gp"
files[layoutSource] = contents

for _, kind in ipairs({"read", "inputClose", "open", "write", "outputClose", "rename"}) do
    failure = kind
    assert(not pcall(exporter.export, destination), kind)
    assert(files[destination] == nil and files[destination .. ".tmp"] == nil, kind)
end
failure = nil
exporter.export(destination)
assert(files[destination] == contents)

-- Integration: record only once per active session; missing metadata must be harmless.
local telemetry = dofile("src/telemetry.lua")
local car = {lapCount=0, resetCounter=0, isLapValid=true}
local function countExports()
    local count = 0
    for path in pairs(files) do
        if path:match("^apps/lua/ACInputTrace/telemetry/.*_track_sections%.ini$") then
            assert(files[path] == contents)
            count = count + 1
        end
    end
    return count
end
local before = reads[layoutSource]
telemetry.updateLapState(car)
assert(reads[layoutSource] == before)
recording, sim.isPaused = true, true
telemetry.updateLapState(car)
assert(reads[layoutSource] == before)
sim.isPaused = false
telemetry.updateLapState(car)
telemetry.updateLapState(car)
car.resetCounter = 1
telemetry.updateLapState(car)
assert(reads[layoutSource] == before + 1 and countExports() == 1)
recording = false
telemetry.updateLapState(car)
recording = true
telemetry.updateLapState(car)
assert(reads[layoutSource] == before + 1)
sim.currentSessionIndex = 1
failure = "metadata"
telemetry.updateLapState(car)
assert(reads[layoutSource] == before + 2 and countExports() == 2)
failure = nil
sim.currentSessionIndex = 2
files[layoutSource] = nil
telemetry.updateLapState(car)
local logCount = #logs
telemetry.updateLapState(car)
assert(reads[layoutSource] == before + 3 and countExports() == 2 and #logs == logCount)

io.open, os.rename, os.remove = originalOpen, originalRename, originalRemove
print("Track sections tests passed")
