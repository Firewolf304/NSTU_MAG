using Monitoring.Shared.Configuration;
using Monitoring.Shared.Models;

namespace Monitoring.RemoteObjectsHost.Services;

public sealed class StateSimulator
{
    private readonly SimulationConfiguration _configuration;
    private readonly ObjectState[] _states;

    public StateSimulator(SimulationConfiguration configuration)
    {
        if (configuration.ObjectCount < 1)
            throw new ArgumentOutOfRangeException(nameof(configuration.ObjectCount), "Количество объектов должно быть положительным.");
        if (configuration.MinimumTransitionIntervalMilliseconds < 1 ||
            configuration.MaximumTransitionIntervalMilliseconds < configuration.MinimumTransitionIntervalMilliseconds)
            throw new ArgumentException("Некорректный диапазон интервалов перехода.");

        _configuration = configuration;
        _states = Enumerable.Repeat(ObjectState.Working, configuration.ObjectCount).ToArray();
    }

    public IEnumerable<StateChangeMessage> GetInitialStates() =>
        _states.Select((state, index) => new StateChangeMessage(index + 1, state, DateTimeOffset.UtcNow));

    public async Task<StateChangeMessage> GetNextTransitionAsync(CancellationToken cancellationToken)
    {
        var interval = Random.Shared.Next(
            _configuration.MinimumTransitionIntervalMilliseconds,
            _configuration.MaximumTransitionIntervalMilliseconds + 1);
        await Task.Delay(interval, cancellationToken);

        var index = Random.Shared.Next(_states.Length);
        _states[index] = _states[index] == ObjectState.Working ? ObjectState.Faulty : ObjectState.Working;
        return new StateChangeMessage(index + 1, _states[index], DateTimeOffset.UtcNow);
    }
}
