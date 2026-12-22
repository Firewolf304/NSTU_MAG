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
  ASSERT_EQ(processes, 10) << "Run tests with mpiexec -n 10";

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
  check_case({"lab4", "7", "9", "--ones", "--verify"},
             "Result: 9 9 9 9 9 9 9\n");
}

TEST(MatrixVectorMpi, OnesWithEmptyBlocks) {
  check_case({"lab4", "2", "1", "--ones", "--verify"}, "Result: 1 1\n");
}

TEST(MatrixVectorMpi, RandomRectangularMatrix) {
  check_case({"lab4", "13", "8", "--verify"}, "Result:");
}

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