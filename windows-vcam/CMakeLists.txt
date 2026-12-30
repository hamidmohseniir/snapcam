cmake_minimum_required(VERSION 3.20)
project(SnapCamVirtualCam LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

add_library(SnapCamVirtualCam SHARED
    SnapCamVirtualCam.cpp
    SnapCamVirtualCam.h
    SharedFrameBuffer.h
    SnapCamVirtualCam.def
    version.rc
)

target_compile_definitions(SnapCamVirtualCam PRIVATE
    UNICODE
    _UNICODE
    WIN32_LEAN_AND_MEAN
    NOMINMAX
    SNAPCAM_VCAM_EXPORTS
)

if(MSVC)
    target_compile_options(SnapCamVirtualCam PRIVATE
        /W4
        /permissive-
        /EHsc
        /utf-8
    )
    # Static CRT: the bundle ships no VC++ redistributable, and this DLL is
    # loaded into other processes that may not have the matching runtime.
    set_property(TARGET SnapCamVirtualCam PROPERTY
        MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>"
    )
endif()

target_link_libraries(SnapCamVirtualCam PRIVATE
    ole32
    oleaut32
    uuid
    winmm
    advapi32
    strmiids
    gdi32
    user32
)

set_target_properties(SnapCamVirtualCam PROPERTIES
    OUTPUT_NAME "SnapCamVirtualCam"
    PREFIX ""
    SUFFIX ".dll"
)
