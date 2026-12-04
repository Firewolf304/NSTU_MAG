using System.Net.Sockets;
using System.Text;
using Monitoring.Shared.Configuration;
using Monitoring.Shared.Models;
using Monitoring.Shared.Networking;

namespace Monitoring.RemoteObjectsHost.Services;

public sealed class StateSender(NetworkConfiguration network)
{
    public async Task SendAsync(StateChangeMessage message, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(network.Host, network.Port, cancellationToken);
        await using var stream = client.GetStream();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: false) { AutoFlush = true };
        await writer.WriteLineAsync(MessageProtocol.Serialize(message).AsMemory(), cancellationToken);
    }
}
