
local telemetry = {}

local sim = ac.getSim()

local currentLap = nil
local sessionIndex = nil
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
    "z"
}, ",") .. "\n"

local function saveLap(car)
    if #rows == 0 then return end

    local filename = string.format(
        "%s_s%d_lap_%03d.csv",
        prefix,
        sessionIndex,
        currentLap + 1
    )

    local resultRow = string.format(
        "%d,%d,%.3f,%d,%d,%d\n",
        sessionIndex,
        currentLap + 1,
        car.previousLapTimeMs / 1000,
        valid and 1 or 0,
        complete and 1 or 0,
        #rows
    )

    local file, err = io.open(filename, "w")

    if not file then
        ac.log("Telemetry export failed: " .. tostring(err))
        return
    end

    file:write(header)
    file:write(table.concat(rows, "\n"))
    file:write("\n")
    file:close()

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
end

function telemetry.updateLapState(car)
    if sim.isPaused then return end

    if currentLap == nil
        or sessionIndex ~= sim.currentSessionIndex
        or resetCounter ~= car.resetCounter
        or car.lapCount < currentLap then

        currentLap = car.lapCount
        sessionIndex = sim.currentSessionIndex
        resetCounter = car.resetCounter
        rows = {}
        valid = car.isLapValid
        complete = false

    elseif car.lapCount > currentLap then

        local ok, err = pcall(saveLap, car)

        if not ok then
            ac.log("Lap export failed: " .. tostring(err))
        end

        currentLap = car.lapCount
        rows = {}
        valid = car.isLapValid
        complete = true
    end

    valid = valid and car.isLapValid
end

function telemetry.record(car, time)
    if sim.isPaused or currentLap == nil then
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
    )
end

ac.log("Telemetry recorder initialized")

return telemetry