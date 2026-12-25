@echo off
rem Double-click to test the Netie hands on this computer. The report files land next to this file,
rem or in the folder given as an argument.
setlocal
set "OUT=%~1"
if "%OUT%"=="" set "OUT=%~dp0"
if "%OUT:~-1%"=="\" set "OUT=%OUT%."
if not exist "%OUT%" mkdir "%OUT%"
echo Testing for about a minute. Please leave the mouse and keyboard alone.
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0selftest.ps1" "%OUT%" > "%OUT%\hands-selftest.log" 2>&1
set "CODE=%ERRORLEVEL%"
type "%OUT%\hands-selftest.log"
echo.
echo The report is hands-report.txt in "%OUT%"
if "%~1"=="" pause
exit /b %CODE%
