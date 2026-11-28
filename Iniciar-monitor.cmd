@echo off
setlocal
cd /d "%~dp0"
set "compiler=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if exist ".monitor-deps\lib\LibreHardwareMonitorLib.dll" if "%~1"=="" (
    set "MONITOR_LAUNCHER=%~f0"
    powershell.exe -NoProfile -Command "$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()); if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { exit 0 }; try { Start-Process -FilePath $env:MONITOR_LAUNCHER -Verb RunAs -ErrorAction Stop; exit 10 } catch { Write-Error $_; exit 1 }"
    if errorlevel 10 exit /b 0
    if errorlevel 1 goto erro
)
if exist ".monitor-deps\lib\LibreHardwareMonitorLib.dll" (
    "%compiler%" /nologo /optimize+ /platform:x64 /define:RYZEN_SENSOR /reference:".monitor-deps\lib\LibreHardwareMonitorLib.dll" /out:MonitorPC.exe Monitor.cs RyzenTemperature.cs
) else (
    "%compiler%" /nologo /optimize+ /platform:x64 /out:MonitorPC.exe Monitor.cs
)
if errorlevel 1 goto erro
MonitorPC.exe %*
if errorlevel 1 goto erro
exit /b 0
:erro
echo.
echo Falha ao iniciar o monitor. Consulte o README.md.
pause
exit /b 1
