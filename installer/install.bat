@echo off
rem KarlsonMP (modded) installer: double click this
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
echo.
pause
