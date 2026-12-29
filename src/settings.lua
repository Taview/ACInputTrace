local settings = {}
local trackGeometry = require("track_geometry")
local geometryStatus = nil
local storage = ac.storage({ recording = true, retention = 100, showBrake = true, showThrottle = true, showSteering = true }, "ACInputTrace")
settings.directory = ac.getFolder(ac.FolderID.Root) .. "/apps/lua/ACInputTrace/telemetry"

function settings.recording()
    return storage.recording
end

function settings.retention()
    return math.max(0, math.floor(storage.retention))
end

local windows = os.getenv("SystemRoot") or "C:\\Windows"

local function launch(filename, arguments)
    local ok, err = pcall(os.runConsoleProcess, {
        filename = filename,
        arguments = arguments,
        assignJob = false
    }, function(error)
        if error then ac.log("Launch failed: " .. tostring(error)) end
    end)
    if not ok then ac.log("Launch failed: " .. tostring(err)) end
end

function settings.visible(channel)
    return storage[channel]
end

function settings.draw()
    ui.text("Visible traces")
    if ui.checkbox("Brake", storage.showBrake) then storage.showBrake = not storage.showBrake end
    if ui.checkbox("Throttle", storage.showThrottle) then storage.showThrottle = not storage.showThrottle end
    if ui.checkbox("Steering", storage.showSteering) then storage.showSteering = not storage.showSteering end
    ui.separator()
    if ui.checkbox("Record telemetry", storage.recording) then
        storage.recording = not storage.recording
    end
    local value, changed = ui.slider("Keep last N laps", settings.retention(), 0, 1000, "%.0f", true)
    if changed then storage.retention = math.floor(value) end
    ui.text("0 = unlimited. Cleanup after next successful export.")
    ui.separator()
    ui.text("Track geometry (automatic per recording session)")
    if ui.button("Export track geometry manually (stationary)") then
        local ok, result = pcall(trackGeometry.export, settings.directory)
        geometryStatus = ok and result or ("Geometry export failed: " .. tostring(result))
        ac.log(geometryStatus)
    end
    if geometryStatus then ui.textWrapped(geometryStatus) end
    if ui.button("Browse telemetry folder") then
        launch(windows .. "\\System32\\rundll32.exe", { "url.dll,FileProtocolHandler", (settings.directory:gsub("/", "\\")) })
    end
    if ui.button("Open telemetry viewer") then
        local viewer = ac.getFolder(ac.FolderID.Root) .. "/apps/lua/ACInputTrace/telemetry_viewer.html"
        launch(windows .. "\\System32\\rundll32.exe", { "url.dll,FileProtocolHandler", (viewer:gsub("/", "\\")) })
    end
    if ui.button("Open session replay") then
        local viewer = ac.getFolder(ac.FolderID.Root) .. "/apps/lua/ACInputTrace/session_replay.html"
        launch(windows .. "\\System32\\rundll32.exe", { "url.dll,FileProtocolHandler", (viewer:gsub("/", "\\")) })
    end
end

return settings

