@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build.ps1"
set "SCM_EXIT=%ERRORLEVEL%"
if errorlevel 1 echo Build failed. See the messages above.
pause
exit /b %SCM_EXIT%
