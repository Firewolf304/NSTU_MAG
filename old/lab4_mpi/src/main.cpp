#include <array>
#include <cstdio>
#include <fmt/base.h>
#include <mpi.h>
#include <string>

int main(int argc, char **argv) {
  MPI_Init(&argc, &argv);
  int rank, size;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  MPI_Comm_size(MPI_COMM_WORLD, &size);

#if MPI_METHOD == 1
  constexpr int required_processes = 2;
  constexpr int message_size = 10;
#elif MPI_METHOD >= 2 && MPI_METHOD <= 4
  constexpr int required_processes = 4;
  constexpr int message_size = 4;
#else
#error "MPI_METHOD must be 1, 2, 3 or 4"
#endif
  if (size != required_processes) {
    if (rank == 0)
      fmt::print(stderr, "MPI_METHOD {} requires {} processes\n", MPI_METHOD,
                 required_processes);
    MPI_Finalize();
    return 1;
  }

  std::array<std::array<int, 4>, 4> matrix{};
  if (rank == 0) {
    fmt::println("Matrix:");
    for (int row = 0; row < 4; ++row) {
      for (int col = 0; col < 4; ++col) {
        matrix[row][col] = row * 4 + col + 1;
        fmt::print("{}{}", matrix[row][col], col == 3 ? '\n' : ' ');
      }
    }
  }

  std::array<int, message_size> message{};
  MPI_Datatype datatype;
#if MPI_METHOD == 1
  const std::array<int, 4> lengths{1, 2, 3, 4};
  const std::array<int, 4> displacements{0, 4, 8, 12};
  MPI_Type_indexed(4, lengths.data(), displacements.data(), MPI_INT, &datatype);
  MPI_Type_commit(&datatype);
  if (rank == 0)
    MPI_Send(matrix.data(), 1, datatype, 1, 0, MPI_COMM_WORLD);
  else
    MPI_Recv(message.data(), message_size, MPI_INT, 0, 0, MPI_COMM_WORLD,
             MPI_STATUS_IGNORE);
#elif MPI_METHOD == 2 || MPI_METHOD == 3
  MPI_Datatype vector_type;
#if MPI_METHOD == 2
  MPI_Type_vector(4, 1, 4, MPI_INT, &vector_type);
#else
  MPI_Type_vector(2, 2, 4, MPI_INT, &vector_type);
#endif
  MPI_Type_create_resized(vector_type, 0, sizeof(int), &datatype);
  MPI_Type_commit(&datatype);
  MPI_Type_free(&vector_type);
#if MPI_METHOD == 2
  MPI_Scatter(matrix.data(), 1, datatype, message.data(), message_size, MPI_INT,
              0, MPI_COMM_WORLD);
#else
  const std::array<int, 4> counts{1, 1, 1, 1};
  const std::array<int, 4> displacements{0, 2, 8, 10};
  MPI_Scatterv(matrix.data(), counts.data(), displacements.data(), datatype,
               message.data(), message_size, MPI_INT, 0, MPI_COMM_WORLD);
#endif
#else
  const std::array<int, 2> dimensions{4, 4};
  const std::array<int, 2> block{2, 2};
  if (rank == 0) {
    for (int destination = 1; destination < 4; ++destination) {
      const std::array<int, 2> starts{(destination / 2) * 2,
                                      (destination % 2) * 2};
      MPI_Type_create_subarray(2, dimensions.data(), block.data(), starts.data(),
                               MPI_ORDER_C, MPI_INT, &datatype);
      MPI_Type_commit(&datatype);
      MPI_Send(matrix.data(), 1, datatype, destination, 0, MPI_COMM_WORLD);
      MPI_Type_free(&datatype);
    }
  } else {
    MPI_Recv(message.data(), message_size, MPI_INT, 0, 0, MPI_COMM_WORLD,
             MPI_STATUS_IGNORE);
  }
#endif
#if MPI_METHOD != 4
  MPI_Type_free(&datatype);
#endif
  if (rank != 0) {
    std::string output;
    for (int value : message) {
      if (!output.empty())
        output += ", ";
      output += std::to_string(value);
    }
    fmt::println("Process: {}. Message = {}", rank, output);
  }
  MPI_Finalize();
  return 0;
}