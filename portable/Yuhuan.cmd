@echo off
setlocal
set "runner=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%runner%" (
  echo PowerShell 7 is required. See the included instructions.
  pause
  exit /b 1
)
"%runner%" -NoProfile -File "%~dp0Manage-Yuhuan.ps1" Menu
set "result=%errorlevel%"
pause
exit /b %result%
