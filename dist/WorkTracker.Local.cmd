@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0WorkTracker.Local.ps1"
endlocal
