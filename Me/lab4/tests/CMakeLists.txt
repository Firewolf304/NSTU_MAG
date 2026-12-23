find_package(GTest CONFIG REQUIRED)
find_program(MPIEXEC_EXECUTABLE NAMES mpiexec mpirun HINTS /usr/lib64/openmpi/bin /usr/lib/openmpi/bin REQUIRED)

add_executable(${CMAKE_TEST_PROJECTNAME} test.cpp ../src/main.cpp)
target_include_directories(${CMAKE_TEST_PROJECTNAME} PRIVATE
    "${PROJECT_SOURCE_DIR}/include"
)
target_compile_definitions(${CMAKE_TEST_PROJECTNAME} PRIVATE LAB4_NO_MAIN)
if(DEBUG_TOOL)
    target_compile_definitions(${CMAKE_TEST_PROJECTNAME} PRIVATE DEBUG_TOOL)
endif()
target_link_libraries(${CMAKE_TEST_PROJECTNAME} PRIVATE
    GTest::gtest fmt::fmt PkgConfig::OMPI)

add_test(NAME mpi_matrix_vector
    COMMAND ${MPIEXEC_EXECUTABLE} --oversubscribe --tag-output -n 20 $<TARGET_FILE:${CMAKE_TEST_PROJECTNAME}>)
set_tests_properties(mpi_matrix_vector PROPERTIES PROCESSORS 20 TIMEOUT 120)

add_custom_target(run_all_tests
    DEPENDS ${CMAKE_TEST_PROJECTNAME}
    WORKING_DIRECTORY ${CMAKE_BINARY_DIR}
    COMMAND ${CMAKE_CTEST_COMMAND} --output-on-failure
    USES_TERMINAL)