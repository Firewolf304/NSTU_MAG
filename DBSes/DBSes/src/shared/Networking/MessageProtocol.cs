using System.Text.Json;
using Monitoring.Shared.Models;

namespace Monitoring.Shared.Networking;

public static class MessageProtocol
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Serialize(StateChangeMessage message) => JsonSerializer.Serialize(message, JsonOptions);

    public static StateChangeMessage Deserialize(string payload) =>
        JsonSerializer.Deserialize<StateChangeMessage>(payload, JsonOptions)
        ?? throw new InvalidDataException("Получено пустое сообщение о состоянии.");
}
