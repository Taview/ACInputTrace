-- Export the simulator's AI spline and raw side offsets for offline analysis.
local trackGeometry = {}
local batchSize = 64
local activePath, job, finished = nil, nil, false

local function safeName(value)
    return tostring(value):gsub("[^%w_%-]", "_")
end

local function finite(value)
    return type(value) == "number" and value == value
        and value > -math.huge and value < math.huge
end

local function checkAPI()
    if not ac.hasTrackSpline or not ac.trackProgressToWorldCoordinate
        or not ac.getTrackAISplineSides then
        error("This CSP version does not expose the required track spline API.")
    end
end

local function newCollector()
    local length = ac.getSim().trackLengthM
    if not finite(length) or length <= 0 then
        error("Invalid track length.")
    end
    return {
        count = math.ceil(length), nextIndex = 0,
        rows = { "progress,x,y,z,side_x_m,side_y_m" },
        minWidth = math.huge, maxWidth = 0, suspicious = 0
    }
end

local function collect(data, limit)
    local last = math.min(data.count, data.nextIndex + limit) - 1
    for i = data.nextIndex, last do
        local progress = i / data.count
        local position = ac.trackProgressToWorldCoordinate(progress)
        local sides = ac.getTrackAISplineSides(progress)

        if not position or not sides
            or not finite(position.x) or not finite(position.y) or not finite(position.z)
            or not finite(sides.x) or not finite(sides.y) then
            error(string.format("Invalid spline data at progress %.6f.", progress))
        end

        local width = sides.x + sides.y
        data.minWidth = math.min(data.minWidth, width)
        data.maxWidth = math.max(data.maxWidth, width)
        if sides.x < 0 or sides.y < 0 or width <= 0 then
            data.suspicious = data.suspicious + 1
        end

        data.rows[#data.rows + 1] = string.format("%.9f,%.3f,%.3f,%.3f,%.3f,%.3f",
            progress, position.x, position.y, position.z, sides.x, sides.y)
    end
    data.nextIndex = last + 1
    return data.nextIndex == data.count
end

local function exists(path)
    local file = io.open(path, "r")
    if not file then return false end
    file:close()
    return true
end

local function publish(data, path)
    if exists(path) then error("A geometry export already exists: " .. path) end
    -- Publish only a completed CSV; an interrupted write must not become an input.
    local pending = path .. ".tmp"
    local file, openError = io.open(pending, "w")
    if not file then error("Cannot open geometry export: " .. tostring(openError)) end

    local written, writeError = file:write(table.concat(data.rows, "\n"), "\n")
    local closed, closeError = file:close()
    if not written or not closed then
        os.remove(pending)
        error("Geometry write failed: " .. tostring(writeError or closeError))
    end

    local renamed, renameError = os.rename(pending, path)
    if not renamed then
        os.remove(pending)
        error("Geometry publish failed: " .. tostring(renameError))
    end

    return string.format("Exported %d points; AI width %.2f to %.2f m; %d suspicious samples. %s",
        data.count, data.minWidth, data.maxWidth, data.suspicious, path)
end

function trackGeometry.export(directory)
    local car = ac.getCar(0)
    if not car or math.abs(car.speedKmh) > 1 then
        error("Stop the car before exporting track geometry.")
    end
    checkAPI()
    if not ac.getTrackLayout then
        error("This CSP version does not expose the track layout API.")
    end
    if not ac.hasTrackSpline() then
        error("No AI spline is available for this track layout.")
    end
    local data = newCollector()
    collect(data, data.count)
    local layout = ac.getTrackLayout()
    local name = "track_geometry_" .. safeName(ac.getTrackID()) .. "_"
        .. (layout and layout ~= "" and safeName(layout) or "default")
        .. "_" .. os.date("%Y%m%d_%H%M%S") .. ".csv"
    return publish(data, directory .. "/" .. name)
end

local function update()
    if not job then
        checkAPI()
        if not ac.hasTrackSpline() then return end
        if exists(activePath) then
            finished = true
            return
        end
        job = newCollector()
    end
    if collect(job, batchSize) then
        ac.log(publish(job, activePath))
        job, finished = nil, true
    end
end

-- Capture once per recording session, outside the 60 Hz recording path.
-- A stopped or changed session discards any unpublished partial data.
function trackGeometry.updateSession(path, recording)
    if path ~= activePath then
        activePath, job, finished = path, nil, false
    end
    if not recording then
        job = nil
        return
    end
    if not path or finished then return end
    local ok, err = pcall(update)
    if not ok then
        job, finished = nil, true
        ac.log("Automatic geometry export failed: " .. tostring(err))
    end
end

return trackGeometry
