using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using JobProvider.Domain.Entities.Config;

namespace JobProvider.Core.Infrastructure;

/// <summary>
/// Первичная инициализация: миграции + сидирование <see cref="ProviderApiKey"/> и <see cref="SearchQuery"/>
/// из конфигурации. Работает один раз при старте, до основного цикла диспетчера.
/// <para>
/// Важно: для новых запросов <c>NextRunAt</c> проставляется с небольшим случайным jitter'ом,
/// чтобы после cold-start несколько запросов не «выстрелили» одновременно.
/// </para>
/// </summary>
public class DatabaseInitializer(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Применяем миграции; если их нет — гарантируем создание схемы.
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MigrateAsync упал, пробую EnsureCreated");
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        await SeedProviderKeysAsync(db, cancellationToken);
        await SeedSearchQueriesAsync(db, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task SeedProviderKeysAsync(AppDbContext db, CancellationToken ct)
    {
        var configured = configuration.GetSection("ProviderKeys").Get<List<ProviderKeyConfig>>() ?? [];
        foreach (var cfg in configured)
        {
            if (!Enum.TryParse<ProviderType>(cfg.Provider, true, out var providerType)) continue;

            var existing = await db.ProviderApiKeys
                .FirstOrDefaultAsync(k => k.Provider == providerType && k.Name == cfg.Name, ct);

            if (existing is null)
            {
                db.ProviderApiKeys.Add(new ProviderApiKey
                {
                    Id = Guid.NewGuid(),
                    Provider = providerType,
                    Name = cfg.Name,
                    Token = cfg.Token ?? "",
                    ClientId = cfg.ClientId,
                    ClientSecret = cfg.ClientSecret,
                    UserAgent = cfg.UserAgent,
                    MaxRequestsPerSecond = cfg.MaxRequestsPerSecond,
                    MaxRequestsPerMinute = cfg.MaxRequestsPerMinute,
                    Priority = cfg.Priority,
                    IsActive = cfg.Active
                });
                logger.LogInformation("Seed API-ключ: {Name} для {Provider}", cfg.Name, providerType);
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedSearchQueriesAsync(AppDbContext db, CancellationToken ct)
    {
        var configured = configuration.GetSection("SeedQueries").Get<List<SeedQueryConfig>>() ?? [];
        var rnd = Random.Shared;

        foreach (var cfg in configured)
        {
            var query = await db.SearchQueries
                .Include(q => q.BlacklistPhrases)
                .FirstOrDefaultAsync(q => q.Text == cfg.Text && q.Region == cfg.Region, ct);

            if (query is null)
            {
                var interval = TimeSpan.FromMinutes(cfg.RefreshIntervalMinutes <= 0 ? 30 : cfg.RefreshIntervalMinutes);

                // Jitter: 0..30 сек, чтобы новые запросы не стартовали одновременно.
                var jitter = TimeSpan.FromSeconds(rnd.Next(0, 30));
                query = new SearchQuery
                {
                    Id = Guid.NewGuid(),
                    Text = cfg.Text,
                    Region = cfg.Region,
                    RefreshInterval = interval,
                    NextRunAt = DateTimeOffset.UtcNow + jitter
                };
                db.SearchQueries.Add(query);

                logger.LogInformation("Seed SearchQuery: '{Text}' ({Region}), interval={Interval}", cfg.Text, cfg.Region, interval);
            }

            // Seed-конфигурация только ДОБАВЛЯЕТ фразы: ручные изменения через API не стираются.
            var existingPhrases = query.BlacklistPhrases
                .Select(p => p.Phrase)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var phrasesToAdd = (cfg.BlacklistPhrases ?? [])
                .Select(p => p.Trim())
                .Where(p => p.Length is > 0 and <= 500)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(p => existingPhrases.Add(p))
                .Select(p => new SearchQueryBlacklistPhrase
                {
                    Id = Guid.NewGuid(),
                    SearchQueryId = query.Id,
                    Phrase = p
                })
                .ToList();

            if (phrasesToAdd.Count == 0) continue;

            // Добавляем непосредственно в DbSet: изменять SearchQuery ради дочерних записей
            // не нужно. Это также исключает UPDATE родительской строки при старте приложения.
            db.SearchQueryBlacklistPhrases.AddRange(phrasesToAdd);
            logger.LogInformation("Добавлено {Count} seed-фраз в чёрный список запроса '{Text}'", phrasesToAdd.Count, cfg.Text);
        }
        await db.SaveChangesAsync(ct);
    }
}
