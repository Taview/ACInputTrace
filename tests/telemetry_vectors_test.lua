-- Run from the repository root with Lua.
package.path = "src/?.lua;" .. package.path
local header, body, metadataHeader, metadataRow, metadataCount = nil,nil,nil,nil,0
local mockSettings = {recording = function() return true end, retention = function() return 0 end}
package.loaded.settings = mockSettings
local sim = {isPaused=false, currentSessionIndex=0, trackLengthM=1000}
local car = {lapCount=0,resetCounter=0,isLapValid=true,lapTimeMs=1000,splinePosition=.4,speedKmh=36,brake=.1,gas=.5,steer=10,gear=2,rpm=2000,position={x=1,y=2,z=3},look={x=0,y=0,z=1},velocity={x=1,y=0,z=10},up={x=0,y=1,z=0},previousLapTimeMs=1000}
ac = {getSim=function() return sim end,getCarID=function() return "car" end,getTrackID=function() return "track" end,log=function()end}
local originalOpen, originalRename = io.open, os.rename
os.rename=function(a,b) assert(a==b..".tmp");return true end
io.open = function(path,mode)
    if path:match("_session%.csv%.tmp$") then return {write=function(_,h,b) metadataHeader,metadataRow=h,b;metadataCount=metadataCount+1;return true end,close=function()return true end} end
    if mode=="w" then return {write=function(_,h,b) header,body=h,b;return true end,close=function()return true end} end
    return {seek=function()return 1 end,write=function()return true end,close=function()return true end}
end
local telemetry = dofile("src/telemetry.lua")
telemetry.updateLapState(car)
telemetry.record(car,1)
car.look=nil;car.velocity=nil;car.up=nil
telemetry.record(car,1.02)
car.lapCount=1
telemetry.updateLapState(car)
assert(metadataCount==1 and metadataHeader:find("track_length_m",1,true))
assert(metadataRow:match(",0,car,track,,1000%.000"))
assert(header:find("look_x,look_y,look_z,velocity_x,velocity_y,velocity_z,up_x,up_y,up_z",1,true))
local first, second = body:match("([^\n]+)\n([^\n]+)")
assert(first:match(",0%.000000,0%.000000,1%.000000,1%.000000,0%.000000,10%.000000,0%.000000,1%.000000,0%.000000$"),first)
assert(second:match(",,,,,,,,,$"),second)
local _, n1=first:gsub(",","")
local _, n2=second:gsub(",","")
local _, nh=header:gsub(",","")
assert(n1==nh and n2==nh)
assert(loadfile("src/settings.lua"))
io.open,os.rename=originalOpen,originalRename
print("Telemetry vector tests passed")
