cmake_minimum_required(VERSION 3.20)
project(SnapCamMfVirtualCam LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

add_library(SnapCamMfVirtualCam SHARED
    SnapCamMfVirtualCam.cpp
    SnapCamMfVirtualCam.h
    SnapCamMfVirtualCam.def
    version.rc
    ../windows-vcam/SharedFrameBuffer.h
)

target_include_directories(SnapCamMfVirtualCam PRIVATE ../windows-vcam)

target_compile_definitions(SnapCamMfVirtualCam PRIVATE
    UNICODE
    _UNICODE
    WIN32_LEAN_AND_MEAN
    NOMINMAX
    WINVER=0x0A00
    _WIN32_WINNT=0x0A00
)

if(MSVC)
    target_compile_options(SnapCamMfVirtualCam PRIVATE /W4 /permissive- /EHsc /utf-8)
    # Static CRT: Frame Server loads this DLL as Local Service; it must not
    # depend on a VC++ redistributable that an ordinary user's PC may lack.
    set_property(TARGET SnapCamMfVirtualCam PROPERTY
        MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
endif()

target_link_libraries(SnapCamMfVirtualCam PRIVATE
    mfplat
    mfuuid
    mf
    mfreadwrite
    ole32
    oleaut32
    uuid
    advapi32
    shlwapi
)

set_target_properties(SnapCamMfVirtualCam PROPERTIES
    OUTPUT_NAME "SnapCamMfVirtualCam"
    PREFIX ""
    SUFFIX ".dll"
)
