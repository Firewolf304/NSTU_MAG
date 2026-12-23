#include <algorithm>
#include <charconv>
#include <climits>
#include <cstdio>
#include <fmt/core.h>
#include <iostream>
#include <mpi.h>
#include <random>
#include <string_view>
#include <utility>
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
                   "[--no-output] [--verify] [--debug]\n"
                   "ROWS and COLS default to environment or .env values.\n"
                   "Dimensions must be positive and ROWS*COLS <= INT_MAX.\n");
    return 1;
  }
#ifdef DEBUG_TOOL
  if (rank == 0)
    fmt::print(stderr, "ARGS: ROWS={} COLS={} FLAGS={:08b} PROCESSES={}\n",
               rows, cols, std::to_underlying(options), processes);
#endif
  int dims[2] = {0, 0}, periods[2] = {0, 0};
  MPI_Dims_create(processes, 2, dims);
  MPI_Comm cart, row_comm, col_comm;
  MPI_Cart_create(MPI_COMM_WORLD, 2, dims, periods, 0, &cart);
  int coords[2];
  MPI_Cart_coords(cart, rank, 2, coords);
  int keep_row[2] = {0, 1}, keep_col[2] = {1, 0};
  MPI_Cart_sub(cart, keep_row, &row_comm);
  MPI_Cart_sub(cart, keep_col, &col_comm);
  const int local_rows = size_of(rows, dims[0], coords[0]);
  const int local_cols = size_of(cols, dims[1], coords[1]);
#ifdef DEBUG_TOOL
  fmt::print(stderr,
             "BLOCK: RANK={} GRID={}x{} COORDS={},{} OFFSET={},{} SIZE={}x{}\n",
             rank, dims[0], dims[1], coords[0], coords[1],
             offset_of(rows, dims[0], coords[0]),
             offset_of(cols, dims[1], coords[1]), local_rows, local_cols);
#endif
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
  MPI_Barrier(cart);
  const double start = MPI_Wtime();
  // each collective sends a rectangular subarray directly from the original
  // matrix.
  std::vector<int> counts(processes, 0), displacements(processes, 0);
  for (int r = 0; r < dims[0]; ++r) {
    for (int c = 0; c < dims[1]; ++c) {
      const int subrows = size_of(rows, dims[0], r);
      const int subcols = size_of(cols, dims[1], c);
      if (subrows == 0 || subcols == 0)
        continue;
      int destination_coords[2] = {r, c}, destination;
      MPI_Cart_rank(cart, destination_coords, &destination);
      MPI_Datatype subarray = MPI_DATATYPE_NULL;
      if (rank == 0) {
        int sizes[2] = {rows, cols}, subsizes[2] = {subrows, subcols};
        int starts[2] = {offset_of(rows, dims[0], r),
                         offset_of(cols, dims[1], c)};
        MPI_Type_create_subarray(2, sizes, subsizes, starts, MPI_ORDER_C,
                                 MPI_DOUBLE, &subarray);
        MPI_Type_commit(&subarray);
        counts[destination] = 1;
      }
      MPI_Scatterv(matrix.data(), counts.data(), displacements.data(),
                   rank == 0 ? subarray : MPI_DOUBLE, block.data(),
                   rank == destination ? subrows * subcols : 0, MPI_DOUBLE, 0,
                   cart);
      if (rank == 0) {
        counts[destination] = 0;
        MPI_Type_free(&subarray);
      }
    }
  }
#ifdef DEBUG_TOOL
  fmt::print(stderr, "MATRIX: RANK={} DISTRIBUTION COMPLETE\n", rank);
#endif
  // the first Cartesian row receives the vector segments; columns broadcast
  // them.
  if (coords[0] == 0) {
    std::vector<int> vcounts(dims[1]), offsets(dims[1]);
    for (int c = 0; c < dims[1]; ++c) {
      int row_rank;
      MPI_Cart_rank(row_comm, &c, &row_rank);
      vcounts[row_rank] = size_of(cols, dims[1], c);
      offsets[row_rank] = offset_of(cols, dims[1], c);
    }
    int origin = 0, row_root;
    MPI_Cart_rank(row_comm, &origin, &row_root);
    MPI_Scatterv(vector.data(), vcounts.data(), offsets.data(), MPI_DOUBLE,
                 part_vector.data(), local_cols, MPI_DOUBLE, row_root,
                 row_comm);
  }
  int origin = 0, col_root;
  MPI_Cart_rank(col_comm, &origin, &col_root);
  MPI_Bcast(part_vector.data(), local_cols, MPI_DOUBLE, col_root, col_comm);
#ifdef DEBUG_TOOL
  fmt::print(stderr, "VECTOR: RANK={} PART SIZE={}\n", rank, local_cols);
#endif
  for (int i = 0; i < local_rows; ++i)
    for (int j = 0; j < local_cols; ++j)
      partial[i] +=
          block[static_cast<std::size_t>(i) * local_cols + j] * part_vector[j];
#ifdef DEBUG_TOOL
  fmt::print(stderr, "RESULT: RANK={} PARTIAL SIZE={}\n", rank, local_rows);
#endif

  std::vector<double> result;
  if (rank == 0) {
    result.assign(rows, 0.0);
    for (int source = 0; source < processes; ++source) {
      int source_coords[2];
      MPI_Cart_coords(cart, source, 2, source_coords);
      const int count = size_of(rows, dims[0], source_coords[0]);
      std::vector<double> received(count);
      if (source == 0)
        received = partial;
      else
        MPI_Recv(received.data(), count, MPI_DOUBLE, source, 0, cart,
                 MPI_STATUS_IGNORE);
      const int offset = offset_of(rows, dims[0], source_coords[0]);
      for (int i = 0; i < count; ++i)
        result[offset + i] += received[i];
    }
  } else {
    MPI_Send(partial.data(), local_rows, MPI_DOUBLE, 0, 0, cart);
  }
  const double elapsed = MPI_Wtime() - start;
#ifdef DEBUG_TOOL
  if (rank == 0)
    fmt::print(stderr, "RESULT: GATHERED SIZE={}\n", rows);
#endif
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
  MPI_Bcast(&success, 1, MPI_INT, 0, cart);
  MPI_Comm_free(&row_comm);
  MPI_Comm_free(&col_comm);
  MPI_Comm_free(&cart);
  return success ? 0 : 1;
}

#ifndef LAB4_NO_MAIN
int main(int argc, char **argv) {
  MPI_Init(&argc, &argv);
  const int result = run_application(argc, argv);
  MPI_Finalize();
  return result;
}
#endif