using Microsoft.Data.Sqlite;
using Monitoring.Shared.Models;

namespace Monitoring.VisualizationHost.Services;

public sealed class MonitoringEventRepository(string databasePath)
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS StateChanges (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ObjectId INTEGER NOT NULL,
                StateCode INTEGER NOT NULL,
                OccurredAtUtc TEXT NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SaveAsync(StateChangeMessage message, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO StateChanges (ObjectId, StateCode, OccurredAtUtc) VALUES ($objectId, $stateCode, $occurredAtUtc);";
        command.Parameters.AddWithValue("$objectId", message.ObjectId);
        command.Parameters.AddWithValue("$stateCode", (int)message.State);
        command.Parameters.AddWithValue("$occurredAtUtc", message.OccurredAtUtc.UtcDateTime.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
