
local telemetry = {}
local settings = require("settings")
local trackSections = require("track_sections")
local wasRecording = settings.recording()
local waitingForLap = false

local sim = ac.getSim()

local currentLap = nil
local sessionIndex = nil
local geometryPath = nil
local metadataWritten = false
local resetCounter = nil
local valid = true
local complete = false
local rows = {}

local function safeName(value)
    return tostring(value):gsub("[^%w_%-]", "_")
end

local sessionId = os.date("%Y%m%d_%H%M%S")

local prefix = "apps/lua/ACInputTrace/telemetry/"
    .. sessionId
    .. "_" .. safeName(ac.getCarID(0))
    .. "_" .. safeName(ac.getTrackID())

local header = table.concat({
    "lap",
    "time",
    "lap_time",
    "track_position",
    "distance",
    "speed",
    "brake",
    "throttle",
    "steering",
    "gear",
    "rpm",
    "x",
    "y",
    "z",
    "look_x", "look_y", "look_z",
    "velocity_x", "velocity_y", "velocity_z",
    "up_x", "up_y", "up_z"
}, ",") .. "\n"

local function formatLapTime(ms)
    return string.format("%02d:%02d:%02d.%03d",
        math.floor(ms / 3600000), math.floor(ms / 60000) % 60,
        math.floor(ms / 1000) % 60, ms % 1000)
end

local function prune()
    local limit = settings.retention()
    if limit == 0 then return end
    local files = {}
    io.scanDir(settings.directory, "*.csv", function(name, attributes)
        if not attributes.isDirectory and not attributes.isReparsePoint
            and name:match("^%d%d%d%d%d%d%d%d_%d%d%d%d%d%d_[%w_%-]+_s%d+_lap_%d+%.csv$") then
            files[#files + 1] = { name = name, time = attributes.lastWriteTime }
        end
    end)
    table.sort(files, function(a, b)
        if a.time == b.time then return a.name < b.name end
        return a.time < b.time
    end)
    for i = 1, #files - limit do
        local ok, err = os.remove(settings.directory .. "/" .. files[i].name)
        if not ok then ac.log("Retention failed: " .. tostring(err)) end
    end
end

local function saveLap(car)
    if #rows == 0 then return end

    local filename = string.format(
        "%s_s%d_lap_%03d.csv",
        prefix,
        sessionIndex,
        currentLap + 1
    )

    local resultRow = string.format(
        "%d,%d,%s,%d,%d,%d\n",
        sessionIndex,
        currentLap + 1,
        formatLapTime(car.previousLapTimeMs),
        valid and 1 or 0,
        complete and 1 or 0,
        #rows
    )

    local file, err = io.open(filename, "w")

    if not file then
        ac.log("Telemetry export failed: " .. tostring(err))
        return
    end

    local written, writeError = file:write(header, table.concat(rows, "\n"), "\n")
    local closed, closeError = file:close()
    if not written or not closed then
        ac.log("Telemetry write failed: " .. tostring(writeError or closeError))
        return
    end

    local resultsPath = prefix .. "_results.csv"
    local results, resultsError = io.open(resultsPath, "a+")

    if results then
        if results:seek("end") == 0 then
            results:write(
                "session,lap,lap_time,valid,complete,samples\n"
            )
        end

        results:write(resultRow)
        results:close()
    else
        ac.log(
            "Results export failed: "
            .. tostring(resultsError)
        )
    end

    ac.log("Telemetry saved: " .. filename)
    local ok, err = pcall(prune)
    if not ok then ac.log("Retention failed: " .. tostring(err)) end
end

-- Store a small session descriptor once, independent of lap completion.
local function saveSessionMetadata()
    local path = string.format("%s_s%d_session.csv", prefix, sessionIndex)
    local file, err = io.open(path .. ".tmp", "w")
    if not file then error(err) end
    local layout = ac.getTrackLayout and ac.getTrackLayout() or ""
    local row = string.format("%s,%d,%s,%s,%s,%.3f\n",
        sessionId, sessionIndex, safeName(ac.getCarID(0)), safeName(ac.getTrackID()),
        safeName(layout or ""), sim.trackLengthM)
    local written, writeError = file:write(
        "recorded_at,session,car_id,track_id,layout,track_length_m\n", row)
    local closed, closeError = file:close()
    if not written or not closed then
        os.remove(path .. ".tmp")
        error(writeError or closeError)
    end
    local renamed, renameError = os.rename(path .. ".tmp", path)
    if not renamed then
        os.remove(path .. ".tmp")
        error(renameError)
    end
end

function telemetry.updateLapState(car)
    local recording = settings.recording()
    if recording ~= wasRecording then
        rows = {}
        waitingForLap = true
        wasRecording = recording
    end
    if sim.isPaused then return end

    if currentLap == nil
        or sessionIndex ~= sim.currentSessionIndex
        or resetCounter ~= car.resetCounter
        or car.lapCount < currentLap then

        currentLap = car.lapCount
        if sessionIndex ~= sim.currentSessionIndex then
            geometryPath = string.format("%s_s%d_track_geometry.csv", prefix, sim.currentSessionIndex)
            metadataWritten = false
        end
        sessionIndex = sim.currentSessionIndex
        resetCounter = car.resetCounter
        rows = {}
        valid = car.isLapValid
        complete = false

    elseif car.lapCount > currentLap then

        if recording and not waitingForLap then
            local ok, err = pcall(saveLap, car)
            if not ok then ac.log("Lap export failed: " .. tostring(err)) end
        end
        waitingForLap = not recording

        currentLap = car.lapCount
        rows = {}
        valid = car.isLapValid
        complete = true
    end

    valid = valid and car.isLapValid
    if recording and not metadataWritten then
        metadataWritten = true
        local ok, err = pcall(saveSessionMetadata)
        if not ok then ac.log("Session metadata export failed: " .. tostring(err)) end
        local sectionsPath = string.format("%s_s%d_track_sections.ini", prefix, sessionIndex)
        local exported, message = pcall(trackSections.export, sectionsPath)
        if exported then
            ac.log(message)
        else
            ac.log("Track sections export failed: " .. tostring(message))
        end
    end
end

function telemetry.geometryPath()
    return geometryPath
end

-- Store raw CSP world-space vectors, leaving unsupported data empty (not zero).
local function vectorCSV(v)
    if not v then return ",,," end
    return string.format(",%.6f,%.6f,%.6f", v.x, v.y, v.z)
end

function telemetry.record(car, time)
    if sim.isPaused or currentLap == nil or not wasRecording or waitingForLap then
        return
    end

    local position = car.position

    rows[#rows + 1] = string.format(
        "%d,%.3f,%.3f,%.6f,%.2f,"
        .. "%.2f,%.2f,%.2f,%.2f,%d,"
        .. "%.0f,%.3f,%.3f,%.3f",

        currentLap + 1,
        time,
        car.lapTimeMs / 1000,
        car.splinePosition,
        car.splinePosition * sim.trackLengthM,
        car.speedKmh,
        car.brake * 100,
        car.gas * 100,
        car.steer,
        car.gear,
        car.rpm,
        position.x,
        position.y,
        position.z
    ) .. vectorCSV(car.look)
      .. vectorCSV(car.velocity)
      .. vectorCSV(car.up)
end

ac.log("Telemetry recorder initialized")

return telemetry
