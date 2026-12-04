using System.Net;
using System.Net.Sockets;
using System.Text;
using Monitoring.Shared.Models;
using Monitoring.Shared.Networking;

namespace Monitoring.VisualizationHost.Services;

public sealed class StateReceiver(int port) : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, port);

    public event Func<StateChangeMessage, Task>? MessageReceived;
    public event Action<string>? ReceptionError;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _listener.Start();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                _ = ProcessClientAsync(client, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            _listener.Stop();
        }
    }

    private async Task ProcessClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        await using (var stream = client.GetStream())
        using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
        {
            try
            {
                var payload = await reader.ReadLineAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(payload)) return;

                var message = MessageProtocol.Deserialize(payload);
                var handler = MessageReceived;
                if (handler is not null) await handler(message);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ReceptionError?.Invoke(exception.Message);
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        _listener.Stop();
        return ValueTask.CompletedTask;
    }
}
