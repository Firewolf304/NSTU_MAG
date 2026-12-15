target_link_libraries(${PROJECT_NAME} PRIVATE fmt::fmt)
target_link_libraries(${PROJECT_NAME} PRIVATE PkgConfig::OMPI)
target_compile_definitions(${PROJECT_NAME} PRIVATE MPI_METHOD=${MPI_METHOD})

# local includes
target_include_directories(${PROJECT_NAME} PRIVATE include)