@echo off
setlocal EnableExtensions
title SnapCam Windows Build

cd /d "%~dp0.."
echo [1/4] Building DirectShow Virtual Camera DLL (x64 Release)...
cmake -S windows-vcam -B build-vcam-x64 -A x64
if errorlevel 1 (
    echo [ERROR] CMake configure failed. Ensure Visual Studio C++ Build Tools and CMake are installed.
    pause
    exit /b 1
)
cmake --build build-vcam-x64 --config Release
if errorlevel 1 (
    echo [ERROR] DLL compilation failed.
    pause
    exit /b 1
)

echo [2/4] Building Media Foundation Virtual Camera DLL (x64 Release)...
cmake -S windows-vcam-mf -B build-vcam-mf-x64 -A x64
if errorlevel 1 (
    echo [ERROR] MF CMake configure failed.
    pause
    exit /b 1
)
cmake --build build-vcam-mf-x64 --config Release
if errorlevel 1 (
    echo [ERROR] MF DLL compilation failed.
    pause
    exit /b 1
)

echo [3/4] Publishing .NET 8 WPF Receiver App...
dotnet publish windows-app\SnapCam.Windows.csproj -c Release -r win-x64 --self-contained true -o publish\win-x64
if errorlevel 1 (
    echo [ERROR] dotnet publish failed. Ensure .NET 8 SDK is installed.
    pause
    exit /b 1
)

echo [4/4] Copying virtual camera DLLs to output folder...
copy /Y build-vcam-x64\Release\SnapCamVirtualCam.dll publish\win-x64\ >nul
copy /Y build-vcam-mf-x64\Release\SnapCamMfVirtualCam.dll publish\win-x64\ >nul
if errorlevel 1 (
    echo [ERROR] Failed to copy SnapCamVirtualCam.dll.
    pause
    exit /b 1
)

echo.
echo [SUCCESS] Build completed at publish\win-x64\
pause
exit /b 0
