local history = 10
local sampleRate = 60
local capacity = history * sampleRate + 1
local steeringScale = 100

local timestamps = {}
local brakes = {}
local throttles = {}
local steering = {}

local head = 0
local count = 0
local time = 0
local nextSample = 0
local sampleInterval = 1 / sampleRate

local red = rgbm(1, 0.15, 0.15, 1)
local green = rgbm(0.15, 1, 0.3, 1)
local yellow = rgbm(1, 0.85, 0.1, 1)
local grid = rgbm(1, 1, 1, 0.12)
local background = rgbm(0.025, 0.025, 0.025, 0.85)
local telemetry = require("telemetry")
local settings = require("settings")
local trackGeometry = require("track_geometry")

function script.windowSettings()
    settings.draw()
end

local function clamp(value)
    return math.max(0, math.min(1, value))
end

function script.update(dt)
    time = time + dt

    local car = ac.getCar(0)
    if not car then return end

    telemetry.updateLapState(car)

    if time < nextSample then
        trackGeometry.updateSession(telemetry.geometryPath(), settings.recording())
        return
    end

    -- Preserve the sampling phase, skipping missed slots after long frames.
    nextSample = nextSample + (math.floor((time - nextSample) / sampleInterval) + 1) * sampleInterval

    -- Update live graph
    head = head % capacity + 1
    count = math.min(count + 1, capacity)

    timestamps[head] = time
    brakes[head] = clamp(car.brake)
    throttles[head] = clamp(car.gas)
    steering[head] = clamp(
        math.abs(car.steer) / steeringScale
    )

    -- Record telemetry
    telemetry.record(car, time)
    trackGeometry.updateSession(telemetry.geometryPath(), settings.recording())
end

local function drawTrace(values, color, origin, size)
    local previous = nil

    for offset = 0, count - 1 do
        local index = (head - offset - 1) % capacity + 1
        local age = time - timestamps[index]

        if age > history then break end

        local point = vec2(
            origin.x + size.x * (1 - age / history),
            origin.y + size.y * (1 - values[index])
        )

        if previous then
            ui.drawLine(previous, point, color, 1.5)
        end

        previous = point
    end
end

function script.windowMain()
    local origin = ui.getCursor()
    local size = ui.availableSpace()

    if size.x < 10 or size.y < 10 then return end

    ui.drawRectFilled(origin, origin + size, background)

    for i = 0, 4 do
        local y = origin.y + size.y * i / 4

        ui.drawLine(
            vec2(origin.x, y),
            vec2(origin.x + size.x, y),
            grid
        )
    end

    for i = 1, history - 1 do
        local x = origin.x + size.x * i / history

        ui.drawLine(
            vec2(x, origin.y),
            vec2(x, origin.y + size.y),
            grid
        )
    end

    if settings.visible("showSteering") then drawTrace(steering, yellow, origin, size) end
    if settings.visible("showThrottle") then drawTrace(throttles, green, origin, size) end
    if settings.visible("showBrake") then drawTrace(brakes, red, origin, size) end

    ui.dummy(size)
end