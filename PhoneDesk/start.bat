@echo off
cd /d "%~dp0"
dotnet run --no-launch-profile
if errorlevel 1 pause
