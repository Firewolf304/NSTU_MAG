#include <gtest/gtest.h>
#include <mpi.h>

#include <iostream>
#include <sstream>
#include <string>
#include <vector>

int run_application(int argc, char **argv);

namespace {
void check_case(const std::vector<std::string> &arguments,
                const std::string &expected_result) {
  int rank, processes;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  MPI_Comm_size(MPI_COMM_WORLD, &processes);
  // ASSERT_EQ(processes, 10) << "Run tests with mpiexec -n 10";
  if (rank == 0)
    std::cout << "processes=" << processes << "\n";

  std::vector<std::string> storage = arguments;
  std::vector<char *> argv;
  for (auto &argument : storage)
    argv.push_back(argument.data());
  argv.push_back(nullptr);

  std::ostringstream output;
  auto *original = std::cout.rdbuf(output.rdbuf());
  const int status =
      run_application(static_cast<int>(storage.size()), argv.data());
  std::cout.rdbuf(original);
  EXPECT_EQ(status, 0);
  if (rank == 0) {
    std::cout << output.str();
    EXPECT_NE(output.str().find("Verification: OK\n"), std::string::npos);
    EXPECT_NE(output.str().find(expected_result), std::string::npos);
  }
}
} // namespace

TEST(MatrixVectorMpi, OnesUnevenBlocks) {
  int rank;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  if (rank == 0)
    std::cout << "ARGS: ROWS=7 COLS=9 ONES VERIFY\n";
  check_case({"lab4", "7", "9", "--ones", "--verify"},
             "Result: 9 9 9 9 9 9 9\n");
}

TEST(MatrixVectorMpi, OnesWithEmptyBlocks) {
  int rank;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  if (rank == 0)
    std::cout << "ARGS: ROWS=2 COLS=1 ONES VERIFY\n";
  check_case({"lab4", "2", "1", "--ones", "--verify"}, "Result: 1 1\n");
}

TEST(MatrixVectorMpi, RandomRectangularMatrix) {
  int rank;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  if (rank == 0)
    std::cout << "ARGS: ROWS=13 COLS=8 ONES VERIFY\n";
  check_case({"lab4", "13", "8", "--verify"}, "Result:");
}

TEST(MatrixVectorMpi, RandomMatrix) {
  int rank;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  if (rank == 0)
    std::cout << "ARGS: ROWS=20 COLS=20 ONES VERIFY\n";
  check_case({"lab4", "13", "8", "--verify"}, "Result:");
}

// test .env
/*
TEST(MatrixVectorMpi, EnvironmentDefaultsAndArgumentOverrides) {
  setenv("ROWS", "2", 1);
  setenv("COLS", "3", 1);
  check_case({"lab4", "--ones", "--verify"}, "Result: 3 3\n");
  check_case({"lab4", "--ones", "1", "--verify"}, "Result: 3\n");
  check_case({"lab4", "1", "2", "--ones", "--verify"}, "Result: 2\n");
  unsetenv("ROWS");
  unsetenv("COLS");
}

// get FUCKING INVALID
TEST(MatrixVectorMpi, InvalidDefaultsAndExtraArguments) {
  setenv("ROWS", "", 1);
  setenv("COLS", "", 1);
  char program[] = "lab4";
  char one[] = "1";
  char *missing[] = {program, nullptr};
  char *extra[] = {program, one, one, one, nullptr};
  EXPECT_EQ(run_application(1, missing), 1);
  EXPECT_EQ(run_application(4, extra), 1);
  unsetenv("ROWS");
  unsetenv("COLS");
}*/

int main(int argc, char **argv) {
  MPI_Init(&argc, &argv);
  ::testing::InitGoogleTest(&argc, argv);
  int rank;
  MPI_Comm_rank(MPI_COMM_WORLD, &rank);
  if (rank != 0) {
    auto &listeners = ::testing::UnitTest::GetInstance()->listeners();
    delete listeners.Release(listeners.default_result_printer());
  }
  const int local_result = RUN_ALL_TESTS();
  int global_result = 0;
  MPI_Allreduce(&local_result, &global_result, 1, MPI_INT, MPI_MAX,
                MPI_COMM_WORLD);
  MPI_Finalize();
  return global_result;
}