using System.Text.Json;
using JobProvider.Domain.Enums;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Services;

/// <summary>
/// Кэш-сервис для вакансий и данных провайдеров (Redis).
/// </summary>
public class VacancyCacheService(IDistributedCache cache, ILogger<VacancyCacheService> logger)
{
    private static string VacancyKey(ProviderType provider, string externalId) =>
        $"vacancy:{provider}:{externalId}";

    private static string SearchResultKey(ProviderType provider, string query, int page) =>
        $"search:{provider}:{query}:p{page}";

    private static string VacancyHashKey(ProviderType provider, string externalId) =>
        $"vacancy_hash:{provider}:{externalId}";

    /// <summary>
    /// Получить кэшированный хэш вакансии (для быстрого обнаружения изменений).
    /// </summary>
    public async Task<string?> GetVacancyHashAsync(ProviderType provider, string externalId, CancellationToken ct = default)
    {
        try
        {
            return await cache.GetStringAsync(VacancyHashKey(provider, externalId), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ошибка чтения хэша из кэша для {Provider}:{ExternalId}", provider, externalId);
            return null;
        }
    }

    /// <summary>
    /// Сохранить хэш вакансии в кэш.
    /// </summary>
    public async Task SetVacancyHashAsync(ProviderType provider, string externalId, string hash,
        TimeSpan? expiry = null, CancellationToken ct = default)
    {
        try
        {
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiry ?? TimeSpan.FromHours(2)
            };
            await cache.SetStringAsync(VacancyHashKey(provider, externalId), hash, options, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ошибка записи хэша в кэш для {Provider}:{ExternalId}", provider, externalId);
        }
    }

    /// <summary>
    /// Кэшировать результат поиска (список ID).
    /// </summary>
    public async Task SetSearchResultAsync(ProviderType provider, string query, int page,
        List<string> vacancyIds, TimeSpan? expiry = null, CancellationToken ct = default)
    {
        try
        {
            var json = JsonSerializer.Serialize(vacancyIds);
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiry ?? TimeSpan.FromMinutes(10)
            };
            await cache.SetStringAsync(SearchResultKey(provider, query, page), json, options, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ошибка записи результата поиска в кэш");
        }
    }

    /// <summary>
    /// Получить кэшированный результат поиска.
    /// </summary>
    public async Task<List<string>?> GetSearchResultAsync(ProviderType provider, string query, int page,
        CancellationToken ct = default)
    {
        try
        {
            var json = await cache.GetStringAsync(SearchResultKey(provider, query, page), ct);
            return json is null ? null : JsonSerializer.Deserialize<List<string>>(json);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ошибка чтения результата поиска из кэша");
            return null;
        }
    }

    /// <summary>
    /// Кэшировать сырой JSON вакансии.
    /// </summary>
    public async Task SetVacancyRawAsync(ProviderType provider, string externalId, string rawJson,
        TimeSpan? expiry = null, CancellationToken ct = default)
    {
        try
        {
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiry ?? TimeSpan.FromHours(1)
            };
            await cache.SetStringAsync(VacancyKey(provider, externalId), rawJson, options, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ошибка записи вакансии в кэш");
        }
    }
}
