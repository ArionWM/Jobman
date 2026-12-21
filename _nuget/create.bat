@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0create.ps1"
exit /b %ERRORLEVEL%
