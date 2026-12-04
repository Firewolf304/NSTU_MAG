using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Provider.Abstract.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Services;

/// <summary>
/// Менеджер API-ключей — ротация, выбор доступного ключа, cooldown.
/// </summary>
public class ApiKeyManager(AppDbContext db, ILogger<ApiKeyManager> logger)
{
    /// <summary>
    /// Получить следующий доступный API-ключ для провайдера.
    /// Учитывает: IsActive, CooldownUntil, Priority.
    /// </summary>
    public async Task<ProviderApiKey?> GetAvailableKeyAsync(ProviderType provider, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        var key = await db.ProviderApiKeys
            .Where(k => k.Provider == provider && k.IsActive)
            .Where(k => k.CooldownUntil == null || k.CooldownUntil <= now)
            .OrderBy(k => k.Priority)
            .ThenBy(k => k.LastUsedAt ?? DateTimeOffset.MinValue)
            .FirstOrDefaultAsync(ct);

        if (key is null)
        {
            logger.LogWarning("Нет доступных API-ключей для провайдера {Provider}", provider);
        }

        return key;
    }

    /// <summary>
    /// Зафиксировать сессию ключа.
    /// </summary>
    public async Task SetSession(ProviderSession session, CancellationToken ct = default)
    {
        var key = await db.ProviderApiKeys.FindAsync(session.Id, ct);
        if (key is null) return;
        key.SessionExpiredIn = session.SessionExpiredIn;
        key.SessionToken = session.SessionToken;
        key.LastUsedAt = DateTimeOffset.UtcNow;
        key.SessionTokenType = session.SessionType;
        key.IsSessionActive = true;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Зафиксировать использование ключа.
    /// </summary>
    public async Task RecordUsageAsync(Guid keyId, CancellationToken ct = default)
    {
        var key = await db.ProviderApiKeys.FindAsync([keyId], ct);
        if (key is null) return;

        key.LastUsedAt = DateTimeOffset.UtcNow;
        key.CurrentWindowRequests++;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Поставить ключ на cooldown (rate limit hit).
    /// </summary>
    public async Task SetCooldownAsync(Guid keyId, TimeSpan duration, CancellationToken ct = default)
    {
        var key = await db.ProviderApiKeys.FindAsync([keyId], ct);
        if (key is null) return;

        key.CooldownUntil = DateTimeOffset.UtcNow.Add(duration);
        await db.SaveChangesAsync(ct);

        logger.LogWarning("API-ключ {KeyName} ({KeyId}) поставлен на cooldown до {Until}",
            key.Name, key.Id, key.CooldownUntil);
    }

    /// <summary>
    /// Проверить, не превышен ли лимит запросов для ключа.
    /// </summary>
    public async Task<bool> IsRateLimitedAsync(Guid keyId, CancellationToken ct = default)
    {
        var key = await db.ProviderApiKeys.FindAsync([keyId], ct);
        if (key is null) return true;

        if (key.CooldownUntil.HasValue && key.CooldownUntil > DateTimeOffset.UtcNow)
            return true;

        if (key.MaxRequestsPerMinute.HasValue && key.CurrentWindowRequests >= key.MaxRequestsPerMinute.Value)
            return true;

        return false;
    }

    /// <summary>
    /// Сбросить счётчик окна запросов (вызывается периодически).
    /// </summary>
    public async Task ResetWindowCountersAsync(ProviderType provider, CancellationToken ct = default)
    {
        await db.ProviderApiKeys
            .Where(k => k.Provider == provider)
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.CurrentWindowRequests, 0), ct);
    }
}
