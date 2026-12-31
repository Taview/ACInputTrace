-- Capture the simulator's raw named-section metadata without interpreting it.
local trackSections = {}

local function isPathSegment(value)
    return type(value) == "string" and value ~= "" and value ~= "." and value ~= ".."
        and not value:find("[/\\:%z]")
end

local function sourcePath()
    if not ac.getTrackID or not ac.getTrackLayout or not ac.getFolder
        or not ac.FolderID or not ac.FolderID.Root then
        return nil, "Current track layout or game root API unavailable."
    end

    local track = ac.getTrackID()
    local layout = ac.getTrackLayout()
    local root = ac.getFolder(ac.FolderID.Root)
    if not isPathSegment(track)
        or (layout ~= nil and layout ~= "" and not isPathSegment(layout))
        or type(root) ~= "string" or root == "" then
        return nil, "Invalid track, layout or game root."
    end

    local path = root .. "/content/tracks/" .. track
    if layout and layout ~= "" then path = path .. "/" .. layout end
    return path .. "/data/sections.ini"
end

function trackSections.export(destination)
    local source, reason = sourcePath()
    if not source then return "Track sections unavailable: " .. reason end

    local existing = io.open(destination, "rb")
    if existing then
        existing:close()
        return "Track sections already exported: " .. destination
    end

    local input, openError = io.open(source, "rb")
    if not input then
        return "Track sections unavailable: " .. source .. ": " .. tostring(openError)
    end
    local contents, readError = input:read("*a")
    local closed, closeError = input:close()
    if contents == nil or not closed then
        error("Cannot read track sections: " .. tostring(readError or closeError))
    end

    local pending = destination .. ".tmp"
    local output, outputError = io.open(pending, "wb")
    if not output then error("Cannot open track sections export: " .. tostring(outputError)) end

    local written, writeError = output:write(contents)
    local outputClosed, outputCloseError = output:close()
    if not written or not outputClosed then
        os.remove(pending)
        error("Track sections write failed: " .. tostring(writeError or outputCloseError))
    end

    local renamed, renameError = os.rename(pending, destination)
    if not renamed then
        os.remove(pending)
        error("Track sections publish failed: " .. tostring(renameError))
    end

    return "Track sections exported: " .. destination
end

return trackSections
