@echo off
setlocal
dotnet build "%~dp0viewer\ACInputTrace.slnx" --configuration Debug
if errorlevel 1 exit /b %errorlevel%
dotnet test "%~dp0viewer\ACInputTrace.Tests\ACInputTrace.Tests.csproj" --no-build --configuration Debug
exit /b %errorlevel%
