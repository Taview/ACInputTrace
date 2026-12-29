-- Export the simulator's AI spline and its raw side offsets for offline analysis.
-- Invoked explicitly from settings; never called by the telemetry sampling loop.
local trackGeometry = {}

local function safeName(value)
    return tostring(value):gsub("[^%w_%-]", "_")
end

local function finite(value)
    return type(value) == "number" and value == value
        and value > -math.huge and value < math.huge
end

function trackGeometry.export(directory)
    local car = ac.getCar(0)
    if not car or math.abs(car.speedKmh) > 1 then
        error("Stop the car before exporting track geometry.")
    end
    if not ac.hasTrackSpline or not ac.trackProgressToWorldCoordinate
        or not ac.getTrackAISplineSides or not ac.getTrackLayout then
        error("This CSP version does not expose the required track spline API.")
    end
    if not ac.hasTrackSpline() then
        error("No AI spline is available for this track layout.")
    end

    local length = ac.getSim().trackLengthM
    if not finite(length) or length <= 0 then
        error("Invalid track length.")
    end

    -- One sample per nominal metre of spline progress. Avoid duplicating 0 at 1.
    local count = math.ceil(length)
    local rows = { "progress,x,y,z,side_x_m,side_y_m" }
    local minWidth, maxWidth, suspicious = math.huge, 0, 0
    for i = 0, count - 1 do
        local progress = i / count
        local position = ac.trackProgressToWorldCoordinate(progress)
        local sides = ac.getTrackAISplineSides(progress)

        if not position or not sides
            or not finite(position.x) or not finite(position.y) or not finite(position.z)
            or not finite(sides.x) or not finite(sides.y) then
            error(string.format("Invalid spline data at progress %.6f.", progress))
        end

        local width = sides.x + sides.y
        minWidth = math.min(minWidth, width)
        maxWidth = math.max(maxWidth, width)
        if sides.x < 0 or sides.y < 0 or width <= 0 then
            suspicious = suspicious + 1
        end

        rows[#rows + 1] = string.format("%.9f,%.3f,%.3f,%.3f,%.3f,%.3f",
            progress, position.x, position.y, position.z, sides.x, sides.y)
    end

    local layout = ac.getTrackLayout()
    local name = "track_geometry_" .. safeName(ac.getTrackID()) .. "_"
        .. (layout and layout ~= "" and safeName(layout) or "default")
        .. "_" .. os.date("%Y%m%d_%H%M%S") .. ".csv"
    local path = directory .. "/" .. name
    local existing = io.open(path, "r")
    if existing then
        existing:close()
        error("An export already exists for this second. Try again.")
    end

    -- Publish only a completed CSV; an interrupted write must not become an input.
    local pending = path .. ".tmp"
    local file, openError = io.open(pending, "w")
    if not file then error("Cannot open geometry export: " .. tostring(openError)) end

    local written, writeError = file:write(table.concat(rows, "\n"), "\n")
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
        count, minWidth, maxWidth, suspicious, name)
end

return trackGeometry
