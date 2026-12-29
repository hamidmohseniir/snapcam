@echo off
setlocal EnableExtensions
title Install SnapCam Virtual Camera Driver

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

echo Registering SnapCamVirtualCam.dll...
regsvr32 /s "%DLL%"
if errorlevel 1 (
    echo [ERROR] regsvr32 registration failed.
    pause
    exit /b 1
)

set "MFDLL=%~dp0SnapCamMfVirtualCam.dll"
if not exist "%MFDLL%" set "MFDLL=%~dp0..\publish\win-x64\SnapCamMfVirtualCam.dll"
if exist "%MFDLL%" (
    echo Installing SnapCamMfVirtualCam.dll to ProgramData for Windows Camera...
    if not exist "%ProgramData%\SnapCam" mkdir "%ProgramData%\SnapCam"
    copy /Y "%MFDLL%" "%ProgramData%\SnapCam\SnapCamMfVirtualCam.dll" >nul
    regsvr32 /s "%ProgramData%\SnapCam\SnapCamMfVirtualCam.dll"
    if errorlevel 1 (
        echo [ERROR] Media Foundation camera registration failed.
        pause
        exit /b 1
    )
) else (
    echo [WARN] SnapCamMfVirtualCam.dll not found; Windows Camera support skipped.
)

echo [SUCCESS] SnapCam Virtual Camera registered successfully.
pause
exit /b 0
