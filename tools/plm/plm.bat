@echo off
rem ============================================================
rem  AMX-DT-PLM launcher  (tools\plm\plm.bat)
rem  Double-click : opens the interactive menu (tools\plm\plm.ps1 menu)
rem  With args    : forwarded to plm.ps1, e.g.
rem                   plm.bat status
rem                   plm.bat bom
rem                   plm.bat show EXE-001
rem                   plm.bat change status
rem                   plm.bat baseline -Tag rel/v1.5 -Note "note"
rem  Requires PowerShell 7 (pwsh) and Node >= 22 on PATH.
rem ============================================================
setlocal
set "PS1=%~dp0plm.ps1"
where pwsh >nul 2>nul
if errorlevel 1 (
  echo [X] PowerShell 7 ^(pwsh^) not found on PATH. Install PowerShell 7 first.
  pause
  exit /b 1
)
if "%~1"=="" (
  pwsh -NoProfile -ExecutionPolicy Bypass -File "%PS1%" menu
  set "EC=%ERRORLEVEL%"
  pause
) else (
  pwsh -NoProfile -ExecutionPolicy Bypass -File "%PS1%" %*
  set "EC=%ERRORLEVEL%"
)
exit /b %EC%
