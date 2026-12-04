using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Provider.Abstract.Models;

namespace JobProvider.Provider.Abstract;

/// <summary>
/// Стратегия провайдера вакансий.
/// Каждый провайдер (hh.ru, superjob и т.д.) реализует этот интерфейс.
/// Подход: сначала получить список ID, затем детали каждой вакансии.
/// </summary>
public interface IJobProviderStrategy
{
    /// <summary>
    /// Тип провайдера.
    /// </summary>
    ProviderType ProviderType { get; }

    /// <summary>
    /// Выполнить авторизацию провайдера с переданными учётными данными.
    /// Для OAuth-провайдеров — получить access_token через API.
    /// Для простых провайдеров — установить токен напрямую.
    /// </summary>
    Task<AuthResult> AuthenticateAsync(ProviderCredentials credentials, CancellationToken ct = default);

    /// <summary>
    /// Выполнить установку существующей сессии провайдера.
    /// </summary>
    public Task SetSessionAsync(ProviderSession sessCredentials, CancellationToken ct = default);
    
    /// <summary>
    /// Поиск вакансий — возвращает список ID (и метаданные страницы).
    /// </summary>
    /// <param name="query">Текст запроса (напр. "инженер-программист")</param>
    /// <param name="region">Регион/город (опционально)</param>
    /// <param name="page">Номер страницы</param>
    /// <param name="perPage">Кол-во на страницу</param>
    /// <param name="additionalParams">Дополнительные параметры фильтрации</param>
    /// <param name="ct">Токен отмены</param>
    Task<VacancySearchResult> SearchVacanciesAsync(
        string query,
        string? region = null,
        int page = 0,
        int perPage = 100,
        Dictionary<string, string>? additionalParams = null,
        CancellationToken ct = default);

    /// <summary>
    /// Получить детали одной вакансии по внешнему ID.
    /// </summary>

    /// <summary>
    /// Поиск всех вакансий — возвращает список ID (и метаданные страницы).
    /// </summary>
    /// <param name="run">Раунд сбора данных с провайдера</param>
    /// <param name="query">Текст запроса (напр. "инженер-программист")</param>
    /// <param name="region">Регион/город (опционально)</param>
    /// <param name="ct">Токен отмены</param>
    Task<List<string>> FetchAllVacancyIdsAsync(
        CollectionRun run, 
        string query, 
        string? region = null, 
        CancellationToken ct = default);
    Task<VacancyData?> GetVacancyAsync(string externalId, CancellationToken ct = default);

    /// <summary>
    /// Получить детали нескольких вакансий (batch, если провайдер поддерживает).
    /// Базовая реализация — последовательные запросы, можно переопределить.
    /// </summary>
    async Task<List<VacancyData>> GetVacanciesBatchAsync(
        IEnumerable<string> externalIds,
        CancellationToken ct = default)
    {
        var results = new List<VacancyData>();
        foreach (var id in externalIds)
        {
            ct.ThrowIfCancellationRequested();
            var data = await GetVacancyAsync(id, ct);
            if (data is not null)
                results.Add(data);
        }
        return results;
    }
}
