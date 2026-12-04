using System.Threading.Channels;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.RateLimiting;
using JobProvider.Provider.Abstract;
using JobProvider.Provider.Abstract.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Services;

/// <summary>
/// Оркестратор сбора вакансий.
/// Управляет полным циклом: поиск ID → параллельная загрузка деталей → upsert в БД.
/// Rate-limiting выполняется на уровне HTTP-хендлера через <see cref="ProviderRateLimiterRegistry"/>,
/// поэтому оркестратор не блокирует потоки искусственными задержками.
/// </summary>
public class CollectionOrchestrator(
    IServiceScopeFactory scopeFactory,
    ILogger<CollectionOrchestrator> logger)
{
    private readonly SemaphoreSlim _runLock = new(1, 1);
    private readonly HashSet<(Guid SearchQueryId, ProviderType Provider)> _activeRuns = [];

    /// <summary>
    /// Выполнить раунд сбора для одного SearchQuery по одному провайдеру.
    /// Провайдер и HttpClient резолвятся в отдельном scope, поэтому раунды безопасно
    /// запускать параллельно (в т.ч. через несколько консьюмеров RabbitMQ).
    /// </summary>
    public async Task<CollectionRun> RunCollectionAsync(
        SearchQuery searchQuery, ProviderType providerType,
        int maxConcurrency = 5, bool isForced = false, CancellationToken ct = default)
    {
        var runKey = (searchQuery.Id, providerType);
        await _runLock.WaitAsync(ct);
        try
        {
            if (!_activeRuns.Add(runKey))
            {
                logger.LogWarning(
                    "Сбор для '{Query}' через {Provider} уже выполняется; дублирующая команда пропущена",
                    searchQuery.Text, providerType);
                return new CollectionRun
                {
                    SearchQueryId = searchQuery.Id,
                    Provider = providerType,
                    Status = CollectionStatus.Running,
                    IsForced = isForced,
                    StartedAt = DateTimeOffset.UtcNow
                };
            }
        }
        finally
        {
            _runLock.Release();
        }

        try
        {
        await using var runScope = scopeFactory.CreateAsyncScope();
        var sp = runScope.ServiceProvider;

        var provider = sp.GetServices<IJobProviderStrategy>()
            .FirstOrDefault(p => p.ProviderType == providerType)
            ?? throw new InvalidOperationException($"Провайдер {providerType} не зарегистрирован");

        CollectionRun run;
        {
            var db = sp.GetRequiredService<AppDbContext>();
            var audit = sp.GetRequiredService<AuditService>();

            run = new CollectionRun
            {
                Id = Guid.NewGuid(),
                SearchQueryId = searchQuery.Id,
                Provider = providerType,
                Status = CollectionStatus.Running,
                IsForced = isForced,
                StartedAt = DateTimeOffset.UtcNow
            };
            db.CollectionRuns.Add(run);

            var trackedQuery = await db.SearchQueries.FindAsync([searchQuery.Id], ct);
            if (trackedQuery is not null)
                trackedQuery.LastRunAt = run.StartedAt;

            await db.SaveChangesAsync(ct);

            await audit.LogAsync("CollectionStarted",
                $"Начат сбор: '{searchQuery.Text}' через {providerType} (forced={isForced})",
                providerType, new { searchQuery.Id, RunId = run.Id, IsForced = isForced }, ct);
        }

        try
        {
            // 1. Получить API-ключ и настроить провайдер (ключ фиксируется в контексте scope).
            var apiKey = await SetupProviderKeyAsync(sp, provider, providerType, ct);
            if (apiKey is not null)
                sp.GetRequiredService<ProviderRequestContext>().Current = apiKey;

            // 2. Поиск ID (rate-limit — на уровне HttpClient).
            var allIds = await provider.FetchAllVacancyIdsAsync(run, searchQuery.Text, searchQuery.Region, ct);

            // 3. Параллельная загрузка деталей.
            await ProcessVacanciesAsync(sp, provider, providerType, allIds, searchQuery.Id, run, maxConcurrency, ct);

            // 4. Финализация.
            {
                var db = sp.GetRequiredService<AppDbContext>();
                var tracked = await db.CollectionRuns.FindAsync([run.Id], ct);
                if (tracked is not null)
                {
                    tracked.Status = tracked.Errors > 0 ? CollectionStatus.PartiallyCompleted : CollectionStatus.Completed;
                    tracked.CompletedAt = DateTimeOffset.UtcNow;
                    tracked.TotalFound = run.TotalFound;
                    tracked.Fetched = run.Fetched;
                    tracked.NewVacancies = run.NewVacancies;
                    tracked.UpdatedVacancies = run.UpdatedVacancies;
                    tracked.Errors = run.Errors;
                    await db.SaveChangesAsync(ct);
                }
            }

            logger.LogInformation(
                "Сбор завершён: '{Query}' через {Provider}. Найдено: {Total}, Загружено: {Fetched}, Новых: {New}, Обновлённых: {Updated}, Ошибок: {Errors}",
                searchQuery.Text, providerType, run.TotalFound, run.Fetched, run.NewVacancies, run.UpdatedVacancies, run.Errors);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка сбора для '{Query}' через {Provider}", searchQuery.Text, providerType);

            var db = sp.GetRequiredService<AppDbContext>();
            var tracked = await db.CollectionRuns.FindAsync([run.Id], ct);
            if (tracked is not null)
            {
                tracked.Status = CollectionStatus.Failed;
                tracked.ErrorMessage = ex.Message;
                tracked.CompletedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }

        return run;
        }
        finally
        {
            await _runLock.WaitAsync(CancellationToken.None);
            try
            {
                _activeRuns.Remove(runKey);
            }
            finally
            {
                _runLock.Release();
            }
        }
    }

    private async Task<ProviderApiKey?> SetupProviderKeyAsync(
        IServiceProvider sp, IJobProviderStrategy provider, ProviderType providerType, CancellationToken ct)
    {
        var keyManager = sp.GetRequiredService<ApiKeyManager>();

        var key = await keyManager.GetAvailableKeyAsync(providerType, ct);
        if (key is null)
        {
            logger.LogWarning("Нет доступных API-ключей для {Provider}, работа без токена", providerType);
            return null;
        }

        if (key.IsSessionActive
            && key.SessionExpiredIn.HasValue
            && key.SessionExpiredIn > DateTimeOffset.UtcNow
            && !string.IsNullOrEmpty(key.SessionToken))
        {
            logger.LogInformation("Восстановление существующей сессии для '{KeyName}' (expires: {Expires})",
                key.Name, key.SessionExpiredIn);
            await provider.SetSessionAsync(new ProviderSession
            {
                SessionType = key.SessionTokenType,
                SessionToken = key.SessionToken
            }, ct);
            return key;
        }

        var credentials = new ProviderCredentials
        {
            Id = key.Id,
            Token = key.Token,
            ClientId = key.ClientId,
            ClientSecret = key.ClientSecret,
            UserAgent = key.UserAgent
        };
        var authResult = await provider.AuthenticateAsync(credentials, ct);
        if (authResult is { Error: not true })
        {
            await keyManager.SetSession(new ProviderSession
            {
                Id = key.Id,
                SessionToken = authResult.SessionToken,
                SessionType = authResult.SessionTokenType,
                SessionExpiredIn = authResult.ExpiresAt
            }, ct);
        }
        logger.LogInformation("Используется API-ключ '{KeyName}' для {Provider}", key.Name, providerType);
        return key;
    }

    private async Task ProcessVacanciesAsync(
        IServiceProvider sp,
        IJobProviderStrategy provider, ProviderType providerType,
        List<string> vacancyIds, Guid searchQueryId, CollectionRun run,
        int maxConcurrency, CancellationToken ct)
    {
        var errorCount = 0;
        var fetchedCount = 0;
        var newCount = 0;
        var updatedCount = 0;

        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(maxConcurrency * 2)
        {
            FullMode = BoundedChannelFullMode.Wait
        });

        var producerTask = Task.Run(async () =>
        {
            foreach (var id in vacancyIds)
                await channel.Writer.WriteAsync(id, ct);
            channel.Writer.Complete();
        }, ct);

        // AsyncLocal ключа наследуется потоками Task.Run автоматически; фиксируем явно для надёжности.
        var contextKey = sp.GetRequiredService<ProviderRequestContext>().Current;

        var workers = Enumerable.Range(0, maxConcurrency).Select(_ => Task.Run(async () =>
        {
            if (contextKey is not null)
                sp.GetRequiredService<ProviderRequestContext>().Current = contextKey;

            await foreach (var externalId in channel.Reader.ReadAllAsync(ct))
            {
                try
                {
                    var result = await ProcessSingleVacancyAsync(provider, providerType, externalId, searchQueryId, run, ct);
                    if (result.success)
                    {
                        Interlocked.Increment(ref fetchedCount);
                        if (result.isNew) Interlocked.Increment(ref newCount);
                        if (result.isUpdated) Interlocked.Increment(ref updatedCount);
                    }
                    else
                    {
                        Interlocked.Increment(ref errorCount);
                    }
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref errorCount);
                    logger.LogWarning(ex, "Ошибка обработки вакансии {ExternalId}", externalId);
                }
            }
        }, ct)).ToArray();

        await producerTask;
        await Task.WhenAll(workers);

        run.Errors = errorCount;
        run.Fetched = fetchedCount;
        run.NewVacancies = newCount;
        run.UpdatedVacancies = updatedCount;
    }

    private async Task<(bool success, bool isNew, bool isUpdated)> ProcessSingleVacancyAsync(
        IJobProviderStrategy provider, ProviderType providerType,
        string externalId, Guid searchQueryId, CollectionRun run, CancellationToken ct)
    {
        var data = await provider.GetVacancyAsync(externalId, ct);
        if (data is null)
            return (false, false, false);

        // Каждый воркер — свой scope для БД (thread-safe DbContext).
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<VacancyRepository>();

        var (isNew, isUpdated) = await repo.UpsertVacancyAsync(data, providerType, searchQueryId, run.Id, ct);
        return (true, isNew, isUpdated);
    }

    public async Task<HashSet<(Guid SearchQueryId, ProviderType Provider)>> GetActiveRuns() => _activeRuns;
}
