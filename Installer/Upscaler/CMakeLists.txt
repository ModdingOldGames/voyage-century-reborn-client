# Real-ESRGAN-ncnn-vulkan with a current ncnn. build.py prepares the sources and calls this; see its notes.
cmake_minimum_required(VERSION 3.15)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded") # no Visual C++ runtime needed on the player's PC
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
project(realesrgan-ncnn-vulkan CXX C)
if(NOT CMAKE_BUILD_TYPE)
    set(CMAKE_BUILD_TYPE Release)
endif()
find_package(Threads REQUIRED)
if(MSVC)
    # no time stamps. Two builds in different folders still differ in a few bytes, their pictures don't.
    add_compile_options(/Brepro)
    add_link_options(/Brepro)
endif()

# ncnn: Vulkan through its own small loader (no Vulkan SDK), no OpenMP (no vcomp140.dll), only the layers the model uses.
foreach(on NCNN_VULKAN NCNN_SIMPLEVK NCNN_BUILD_WITH_STATIC_CRT NCNN_DISABLE_RTTI NCNN_DISABLE_EXCEPTION)
    set(${on} ON CACHE BOOL "" FORCE)
endforeach()
foreach(off NCNN_OPENMP NCNN_INT8 NCNN_INSTALL_SDK NCNN_PIXEL_ROTATE NCNN_PIXEL_AFFINE NCNN_PIXEL_DRAWING NCNN_C_API NCNN_AVX512
            NCNN_BUILD_BENCHMARK NCNN_BUILD_TESTS NCNN_BUILD_TOOLS NCNN_BUILD_EXAMPLES)
    set(${off} OFF CACHE BOOL "" FORCE)
endforeach()
set(NEEDED Input Split Concat Convolution Eltwise Interp BinaryOp Crop Flatten InnerProduct Padding Packing Cast PReLU ReLU PixelShuffle Reshape)
file(STRINGS ${NCNN_DIR}/src/CMakeLists.txt LAYERS REGEX "^ncnn_add_layer\\(")
foreach(line ${LAYERS})
    string(REGEX REPLACE "^ncnn_add_layer\\(([A-Za-z0-9_]+).*" "\\1" layer "${line}")
    if(NOT layer IN_LIST NEEDED)
        string(TOLOWER ${layer} layer)
        set(WITH_LAYER_${layer} OFF CACHE BOOL "" FORCE)
    endif()
endforeach()
add_subdirectory(${NCNN_DIR} ncnn EXCLUDE_FROM_ALL)

# The shaders become C arrays.
foreach(shader realesrgan_preproc realesrgan_postproc realesrgan_preproc_tta realesrgan_postproc_tta)
    file(READ ${SOURCE_DIR}/${shader}.comp hex HEX)
    string(REGEX REPLACE "(..)" "0x\\1," hex "${hex}")
    file(WRITE ${CMAKE_CURRENT_BINARY_DIR}/shaders/${shader}.comp.h "static const char ${shader}_comp[] = {${hex}};\n")
endforeach()

add_executable(realesrgan-ncnn-vulkan ${SOURCE_DIR}/main.cpp ${SOURCE_DIR}/realesrgan.cpp)
target_include_directories(realesrgan-ncnn-vulkan PRIVATE ${CMAKE_CURRENT_BINARY_DIR}/shaders)
target_link_libraries(realesrgan-ncnn-vulkan ncnn Threads::Threads)
if(WIN32)
    target_link_libraries(realesrgan-ncnn-vulkan ole32 windowscodecs)
endif()
