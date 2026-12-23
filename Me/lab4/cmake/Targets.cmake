# local includes
target_include_directories(${PROJECT_NAME} PRIVATE include)
target_link_libraries(${PROJECT_NAME} PRIVATE
    fmt::fmt
    PkgConfig::OMPI
)
if(DEBUG_TOOL)
    target_compile_definitions(${PROJECT_NAME} PRIVATE DEBUG_TOOL)
endif()