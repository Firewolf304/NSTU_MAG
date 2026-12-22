#include <algorithm>
#include <charconv>
#include <climits>
#include <cstdio>
#include <fmt/format.h>
#include <iostream>
#include <mpi.h>
#include <random>
#include <string>
#include <string_view>
#include <vector>

#include "dotenv-cpp.hpp"

// flags
namespace {
enum class Options : unsigned {
  none = 0,
  ones = 1u << 0,
  no_output = 1u << 1,
  verify = 1u << 2,
};
constexpr Options &operator|=(Options &lhs, Options rhs) {
  lhs = static_cast<Options>(static_cast<unsigned>(lhs) |
                             static_cast<unsigned>(rhs));
  return lhs;
}
constexpr bool has_option(Options options, Options flag) {
  return (static_cast<unsigned>(options) & static_cast<unsigned>(flag)) != 0;
}
} // namespace

// tools
namespace {
int size_of(int n, int parts, int index) {
  return n / parts + (index < n % parts);
}
int offset_of(int n, int parts, int index) {
  return index * (n / parts) + std::min(index, n % parts);
}
bool positive_int(std::string_view text, int &value) {
  const auto [end, error] =
      std::from_chars(text.data(), text.data() + text.size(), value);
  return error == std::errc{} && end == text.data() + text.size() && value > 0;
}
} // namespace

// main
int run_application(int argc, char **argv) {
  int rank, processes;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  MPI_Comm_size(MPI_COMM_WORLD, &processes);

  // env
  dotenv::init(dotenv::Preserve);
  int rows = 0, cols = 0;
  Options options = Options::none;
  if (dotenv::getenv("ONES") == "1") {
    options |= Options::ones;
  }
  if (dotenv::getenv("VERIFY") == "1") {
    options |= Options::verify;
  }
  if (dotenv::getenv("NOOUTPUT") == "1") {
    options |= Options::no_output;
  }

  // params
  std::string dimensions[] = {dotenv::getenv("ROWS"), dotenv::getenv("COLS")};
  int positional = 0;
  bool valid = true;
  for (int i = 1; i < argc; ++i) {
    const std::string_view option(argv[i]);
    if (option == "--ones")
      options |= Options::ones;
    else if (option == "--no-output")
      options |= Options::no_output;
    else if (option == "--verify")
      options |= Options::verify;
    else if (!option.starts_with('-') && positional < 2)
      dimensions[positional++] = option;
    else
      valid = false;
  }

  // check params
  valid = positive_int(dimensions[0], rows) &&
          positive_int(dimensions[1], cols) && valid;
  if (valid && static_cast<long long>(rows) * cols > INT_MAX)
    valid = false;
  if (!valid) {
    if (rank == 0)
      fmt::println(stderr,
                   "Usage: mpirun -n P program [ROWS [COLS]] [--ones] "
                   "[--no-output] [--verify]\n"
                   "ROWS and COLS default to environment or .env values.\n"
                   "Dimensions must be positive and ROWS*COLS <= INT_MAX.\n");
    return 1;
  }

  // Logical process grid only: no MPI virtual topology is created
  int grid_cols = 1;
  for (int candidate = 1; candidate <= processes / candidate; ++candidate)
    if (processes % candidate == 0)
      grid_cols = candidate;
  const int dims[2] = {processes / grid_cols, grid_cols};
  const int coords[2] = {rank / dims[1], rank % dims[1]};
  const int local_rows = size_of(rows, dims[0], coords[0]);
  const int local_cols = size_of(cols, dims[1], coords[1]);
  std::vector<double> matrix, vector;
  if (rank == 0) {
    matrix.resize(static_cast<std::size_t>(rows) * cols);
    vector.resize(cols);
    std::mt19937 generator(42);
    std::uniform_int_distribution<int> distribution(-9, 9);
    for (auto &v : matrix)
      v = has_option(options, Options::ones) ? 1 : distribution(generator);
    for (auto &v : vector)
      v = has_option(options, Options::ones) ? 1 : distribution(generator);
  }
  std::vector<double> block(static_cast<std::size_t>(local_rows) * local_cols);
  std::vector<double> part_vector(local_cols), partial(local_rows, 0.0);
  MPI_Barrier(MPI_COMM_WORLD);
  const double start = MPI_Wtime();
  constexpr int matrix_tag = 0, vector_tag = 1, result_tag = 2, status_tag = 3;
  if (rank == 0) {
    // keep the original matrix and vector in place! derived types describe
    // each destination's rectangle and vector segment directly
    for (int destination = 0; destination < processes; ++destination) {
      const int r = destination / dims[1], c = destination % dims[1];
      const int subrows = size_of(rows, dims[0], r);
      const int subcols = size_of(cols, dims[1], c);
      const int row_offset = offset_of(rows, dims[0], r);
      const int col_offset = offset_of(cols, dims[1], c);
      if (destination == 0) {
        for (int i = 0; i < subrows; ++i)
          for (int j = 0; j < subcols; ++j)
            block[static_cast<std::size_t>(i) * subcols + j] =
                matrix[static_cast<std::size_t>(row_offset + i) * cols +
                       col_offset + j];
        std::copy_n(vector.begin() + col_offset, subcols, part_vector.begin());
        continue;
      }
      if (subrows > 0 && subcols > 0) {
        int sizes[2] = {rows, cols}, subsizes[2] = {subrows, subcols};
        int starts[2] = {row_offset, col_offset};
        MPI_Datatype subarray;
        MPI_Type_create_subarray(2, sizes, subsizes, starts, MPI_ORDER_C,
                                 MPI_DOUBLE, &subarray);
        MPI_Type_commit(&subarray);
        MPI_Send(matrix.data(), 1, subarray, destination, matrix_tag,
                 MPI_COMM_WORLD);
        MPI_Type_free(&subarray);
      }
      if (subcols > 0) {
        MPI_Datatype segment;
        MPI_Type_contiguous(subcols, MPI_DOUBLE, &segment);
        MPI_Type_commit(&segment);
        MPI_Send(vector.data() + col_offset, 1, segment, destination,
                 vector_tag, MPI_COMM_WORLD);
        MPI_Type_free(&segment);
      }
    }
  } else {
    if (local_rows > 0 && local_cols > 0) {
      MPI_Datatype local_block;
      MPI_Type_contiguous(local_rows * local_cols, MPI_DOUBLE, &local_block);
      MPI_Type_commit(&local_block);
      MPI_Recv(block.data(), 1, local_block, 0, matrix_tag, MPI_COMM_WORLD,
               MPI_STATUS_IGNORE);
      MPI_Type_free(&local_block);
    }
    if (local_cols > 0) {
      MPI_Datatype local_segment;
      MPI_Type_contiguous(local_cols, MPI_DOUBLE, &local_segment);
      MPI_Type_commit(&local_segment);
      MPI_Recv(part_vector.data(), 1, local_segment, 0, vector_tag,
               MPI_COMM_WORLD, MPI_STATUS_IGNORE);
      MPI_Type_free(&local_segment);
    }
  }
  for (int i = 0; i < local_rows; ++i)
    for (int j = 0; j < local_cols; ++j)
      partial[i] +=
          block[static_cast<std::size_t>(i) * local_cols + j] * part_vector[j];

  std::vector<double> result;
  if (rank == 0) {
    result.assign(rows, 0.0);
    for (int source = 0; source < processes; ++source) {
      const int source_row = source / dims[1];
      const int count = size_of(rows, dims[0], source_row);
      std::vector<double> received(count);
      if (source == 0)
        received = partial;
      else
        MPI_Recv(received.data(), count, MPI_DOUBLE, source, result_tag,
                 MPI_COMM_WORLD, MPI_STATUS_IGNORE);
      const int offset = offset_of(rows, dims[0], source_row);
      for (int i = 0; i < count; ++i)
        result[offset + i] += received[i];
    }
  } else {
    MPI_Send(partial.data(), local_rows, MPI_DOUBLE, 0, result_tag,
             MPI_COMM_WORLD);
  }
  const double elapsed = MPI_Wtime() - start;
  int success = 1;
  if (rank == 0) {
    if (has_option(options, Options::verify)) {
      for (int i = 0; i < rows; ++i) {
        double expected = 0;
        for (int j = 0; j < cols; ++j)
          expected +=
              matrix[static_cast<std::size_t>(i) * cols + j] * vector[j];
        if (result[i] != expected)
          success = 0;
      }
      std::cout << "Verification: " << (success ? "OK" : "FAILED") << '\n';
    }
    if (!has_option(options, Options::no_output)) {
      std::cout << "Result:";
      for (double value : result)
        std::cout << ' ' << value;
      std::cout << '\n';
    }
    std::cout << "Time: " << elapsed << " s\n";
  }
  if (rank == 0) {
    for (int destination = 1; destination < processes; ++destination)
      MPI_Send(&success, 1, MPI_INT, destination, status_tag, MPI_COMM_WORLD);
  } else {
    MPI_Recv(&success, 1, MPI_INT, 0, status_tag, MPI_COMM_WORLD,
             MPI_STATUS_IGNORE);
  }
  return success ? 0 : 1;
}

// exec
#ifndef LAB4_NO_MAIN
int main(int argc, char **argv) {
  MPI_Init(&argc, &argv);
  const int result = run_application(argc, argv);
  MPI_Finalize();
  return result;
}
#endif