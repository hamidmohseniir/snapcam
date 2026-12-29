@echo off
setlocal EnableExtensions
title Uninstall SnapCam Virtual Camera Driver

net session >nul 2>&1
if errorlevel 1 (
    echo [ERROR] Please run this script as Administrator.
    pause
    exit /b 1
)

set "DLL=%~dp0SnapCamVirtualCam.dll"
if not exist "%DLL%" set "DLL=%~dp0..\publish\win-x64\SnapCamVirtualCam.dll"
if not exist "%DLL%" (
    echo [ERROR] SnapCamVirtualCam.dll not found.
    pause
    exit /b 1
)

echo Unregistering SnapCamVirtualCam.dll...
regsvr32 /u /s "%DLL%"
if errorlevel 1 (
    echo [ERROR] regsvr32 unregister failed.
    pause
    exit /b 1
)

if exist "%ProgramData%\SnapCam\SnapCamMfVirtualCam.dll" (
    echo Unregistering SnapCamMfVirtualCam.dll...
    regsvr32 /u /s "%ProgramData%\SnapCam\SnapCamMfVirtualCam.dll"
    del /q "%ProgramData%\SnapCam\SnapCamMfVirtualCam.dll" >nul 2>&1
)

echo [SUCCESS] SnapCam Virtual Camera unregistered successfully.
pause
exit /b 0
