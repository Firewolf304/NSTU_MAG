namespace Monitoring.Shared.Models;

public sealed record StateChangeMessage(
    int ObjectId,
    ObjectState State,
    DateTimeOffset OccurredAtUtc);
