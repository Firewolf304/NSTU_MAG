using System.Text.Json;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Services;

/// <summary>
/// Сервис аудита — запись событий системы.
/// </summary>
public class AuditService(AppDbContext db, ILogger<AuditService> logger)
{
    public async Task LogAsync(string eventType, string? message = null,
        ProviderType? provider = null, object? metadata = null, CancellationToken ct = default)
    {
        var entry = new AuditLogEntry
        {
            Id = Guid.NewGuid(),
            EventType = eventType,
            Message = message,
            Provider = provider,
            MetadataJson = metadata is not null ? JsonSerializer.Serialize(metadata) : null,
            Timestamp = DateTimeOffset.UtcNow
        };

        db.AuditLog.Add(entry);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("[Audit] {EventType}: {Message}", eventType, message);
    }
}
