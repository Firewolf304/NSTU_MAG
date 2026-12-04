namespace Monitoring.Shared.Configuration;

public sealed class MonitoringConfiguration
{
    public NetworkConfiguration Network { get; init; } = new();
    public SimulationConfiguration Simulation { get; init; } = new();
}

public sealed class NetworkConfiguration
{
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 5010;
}

public sealed class SimulationConfiguration
{
    public int ObjectCount { get; init; } = 12;
    public int MinimumTransitionIntervalMilliseconds { get; init; } = 1_000;
    public int MaximumTransitionIntervalMilliseconds { get; init; } = 5_000;
}
