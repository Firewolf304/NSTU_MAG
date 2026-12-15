set(CMAKE_TEST_PROJECTNAME "test_${PROJECT_NAME}")
set(MPI_METHOD 1 CACHE STRING "MPI method (1, 2, 3 or 4)")
if(NOT MPI_METHOD MATCHES "^[1-4]$")
    message(FATAL_ERROR "MPI_METHOD must be 1, 2, 3 or 4")
endif()
message(STATUS "Method: ${MPI_METHOD}")
set(CMAKE_CONFIGURATION_TYPES "Debug;Release;RelWithDebInfo;MinSizeRel" CACHE STRING "" FORCE)
set(CMAKE_INTERPROCEDURAL_OPTIMIZATION_RELEASE TRUE) # if cant build with "ld.lld: error: undefined symbol: main" set it to FALSE