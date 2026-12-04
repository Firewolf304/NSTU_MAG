using System.Net.Sockets;
using Monitoring.RemoteObjectsHost.Configuration;
using Monitoring.RemoteObjectsHost.Services;
using Monitoring.Shared.Configuration;

var configurationPath = Path.Combine(AppContext.BaseDirectory, RemoteObjectsSettings.ConfigurationRelativePath);
var configuration = ConfigurationLoader.Load(configurationPath);
var simulator = new StateSimulator(configuration.Simulation);
var sender = new StateSender(configuration.Network);

Console.WriteLine($"Имитация {configuration.Simulation.ObjectCount} объектов. Получатель: {configuration.Network.Host}:{configuration.Network.Port}");
Console.WriteLine("Для остановки нажмите Ctrl+C.");

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };

async Task SendAndLogAsync(Monitoring.Shared.Models.StateChangeMessage message)
{
    try
    {
        await sender.SendAsync(message, cancellation.Token);
        Console.WriteLine($"[{message.OccurredAtUtc.LocalDateTime:T}] Объект {message.ObjectId}: {message.State}");
    }
    catch (SocketException)
    {
        Console.WriteLine("Модуль визуализации недоступен. Повтор будет выполнен при следующем переходе.");
    }
}

foreach (var message in simulator.GetInitialStates())
    await SendAndLogAsync(message);

try
{
    while (!cancellation.IsCancellationRequested)
        await SendAndLogAsync(await simulator.GetNextTransitionAsync(cancellation.Token));
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    Console.WriteLine("Имитация остановлена.");
}
