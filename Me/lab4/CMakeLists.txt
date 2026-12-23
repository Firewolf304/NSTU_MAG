message(STATUS "Selected " $ENV{CMAKE_BUILD_NAME})
cmake_minimum_required(VERSION 3.30.8)
if(DEFINED ENV{CMAKE_PROJECTNAME_ENV} AND NOT "$ENV{CMAKE_PROJECTNAME_ENV}" STREQUAL "")
    project($ENV{CMAKE_PROJECTNAME_ENV})
else()
    project(lab4)
endif()

message(STATUS "C Compiler: ${CMAKE_C_COMPILER}")
message(STATUS "C++ Compiler: ${CMAKE_CXX_COMPILER}")

include(cmake/Options.cmake)
include(cmake/Vcpkg.cmake)
include(cmake/LinkerSettings.cmake)
include(cmake/LocalSet.cmake)

# Standard settings
set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# nvim/vscode clangd helper
set(CMAKE_EXPORT_COMPILE_COMMANDS ON)

# Output directories
set(CMAKE_ARCHIVE_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/lib)
set(CMAKE_LIBRARY_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin)
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin)

# Include src
add_subdirectory(src)

# Packages and main target
include(cmake/Packages.cmake)
add_executable(${PROJECT_NAME} src/main.cpp)

include(cmake/Targets.cmake)


# Add tests

include(CTest)
message(STATUS "BUILD_TESTING value: ${BUILD_TESTING}")
if(BUILD_TESTING)
    add_subdirectory(tests)
endif()

include(cmake/BuildConfig.cmake)