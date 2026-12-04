using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using JobProvider.Domain.Entities;

namespace JobProvider.Infrastructure.RateLimiting;

/// <summary>
/// Реестр rate-limiter'ов по API-ключам провайдеров.
/// Реализация хранит два общих окна на ключ: запросы в секунду и запросы в минуту.
/// Поэтому параллельные раунды сбора и воркеры расходуют одну и ту же квоту ключа,
/// а не получают собственный лимит на каждый раунд.
/// </summary>
public class ProviderRateLimiterRegistry
{
    private readonly ConcurrentDictionary<Guid, KeyRateLimiters> _limiters = new();

    /// <summary>
    /// Дождаться разрешения на 1 запрос через API-ключ. Лимиты разделяются
    /// всеми запросами с одинаковым <see cref="ProviderApiKey.Id"/>.
    /// </summary>
    public async ValueTask WaitAsync(ProviderApiKey key, CancellationToken ct = default)
    {
        var limiters = _limiters.GetOrAdd(key.Id, _ => Build(key));

        using var minuteLease = await limiters.PerMinute.AcquireAsync(1, ct);
        EnsureAcquired(minuteLease);

        using var secondLease = await limiters.PerSecond.AcquireAsync(1, ct);
        EnsureAcquired(secondLease);
    }

    /// <summary>
    /// Сбросить limiter для ключа (например, после смены его настроек).
    /// </summary>
    public void Reset(Guid keyId)
    {
        if (_limiters.TryRemove(keyId, out var old))
            old.Dispose();
    }

    private static void EnsureAcquired(RateLimitLease lease)
    {
        if (!lease.IsAcquired)
            throw new InvalidOperationException("Очередь rate limiter переполнена");
    }

    private static KeyRateLimiters Build(ProviderApiKey key)
    {
        var perSecond = Math.Max(1, key.MaxRequestsPerSecond ?? 1);
        var perMinute = Math.Max(1, key.MaxRequestsPerMinute ?? 60);

        return new KeyRateLimiters(
            new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
            {
                TokenLimit = perSecond,
                TokensPerPeriod = perSecond,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                QueueLimit = int.MaxValue,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true
            }),
            new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = perMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = int.MaxValue,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true
            }));
    }

    private sealed class KeyRateLimiters(RateLimiter perSecond, RateLimiter perMinute) : IDisposable
    {
        public RateLimiter PerSecond { get; } = perSecond;
        public RateLimiter PerMinute { get; } = perMinute;

        public void Dispose()
        {
            PerSecond.Dispose();
            PerMinute.Dispose();
        }
    }
}
