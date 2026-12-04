using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities;

/// <summary>
/// Запись аудита — логирование действий системы.
/// </summary>
public class AuditLogEntry
{
    public Guid Id { get; set; }

    public ProviderType? Provider { get; set; }

    /// <summary>
    /// Тип события: "CollectionStarted", "RateLimitHit", "KeyRotated", "Error" и т.д.
    /// </summary>
    public required string EventType { get; set; }

    /// <summary>
    /// Описание события.
    /// </summary>
    public string? Message { get; set; }

    /// <summary>
    /// Дополнительные данные (JSON).
    /// </summary>
    public string? MetadataJson { get; set; }

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}
