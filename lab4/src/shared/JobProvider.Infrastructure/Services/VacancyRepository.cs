using System.Security.Cryptography;
using System.Text;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Provider.Abstract.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.Services;

/// <summary>
/// Репозиторий вакансий — upsert, обнаружение изменений, снимки.
/// </summary>
public class VacancyRepository(AppDbContext db, VacancyCacheService cacheService, ILogger<VacancyRepository> logger)
{
    /// <summary>
    /// Upsert вакансии: создать или обновить, создать снимок при изменении.
    /// Возвращает (isNew, isUpdated).
    /// </summary>
    public async Task<(bool IsNew, bool IsUpdated)> UpsertVacancyAsync(
        VacancyData data, ProviderType provider, Guid SearchQueryID, Guid? collectionRunId = null, CancellationToken ct = default)
    {
        var contentHash = ComputeHash(data);

        var existing = await db.Vacancies
            .FirstOrDefaultAsync(v => v.ExternalId == data.ExternalId && v.Provider == provider, ct);

        if (existing is null)
        {
            // Новая вакансия
            var vacancy = new Vacancy
            {
                Id = Guid.NewGuid(),
                SearchQueryId = SearchQueryID,
                ExternalId = data.ExternalId,
                Provider = provider,
                Title = data.Title,
                CompanyName = data.CompanyName,
                Location = data.Location,
                SalaryFrom = data.SalaryFrom,
                SalaryTo = data.SalaryTo,
                SalaryCurrency = data.SalaryCurrency,
                Url = data.Url,
                Description = data.Description,
                Experience = data.Experience,
                Employment = data.Employment,
                Schedule = data.Schedule,
                PublishedAt = data.PublishedAt,
                RawJson = data.RawJson,
                ContentHash = contentHash,
                FirstSeenAt = DateTimeOffset.UtcNow,
                LastSeenAt = DateTimeOffset.UtcNow,
            };

            db.Vacancies.Add(vacancy);

            // Создать начальный снимок
            db.VacancySnapshots.Add(new VacancySnapshot
            {
                Id = Guid.NewGuid(),
                VacancyId = vacancy.Id,
                CollectionRunId = collectionRunId,
                ContentHash = contentHash,
                RawJson = data.RawJson,
                SalaryFrom = data.SalaryFrom,
                SalaryTo = data.SalaryTo,
                SalaryCurrency = data.SalaryCurrency,
                CapturedAt = DateTimeOffset.UtcNow,
            });

            await db.SaveChangesAsync(ct);
            await cacheService.SetVacancyHashAsync(provider, data.ExternalId, contentHash, ct: ct);

            return (true, false);
        }

        // Обновление — проверить изменения
        existing.LastSeenAt = DateTimeOffset.UtcNow;

        var isUpdated = existing.ContentHash != contentHash;
        if (isUpdated)
        {
            existing.Title = data.Title;
            existing.CompanyName = data.CompanyName;
            existing.Location = data.Location;
            existing.SalaryFrom = data.SalaryFrom;
            existing.SalaryTo = data.SalaryTo;
            existing.SalaryCurrency = data.SalaryCurrency;
            existing.Url = data.Url;
            existing.Description = data.Description;
            existing.Experience = data.Experience;
            existing.Employment = data.Employment;
            existing.Schedule = data.Schedule;
            existing.PublishedAt = data.PublishedAt;
            existing.RawJson = data.RawJson;
            existing.ContentHash = contentHash;
            existing.LastChangedAt = DateTimeOffset.UtcNow;

            // Снимок изменения
            db.VacancySnapshots.Add(new VacancySnapshot
            {
                Id = Guid.NewGuid(),
                VacancyId = existing.Id,
                CollectionRunId = collectionRunId,
                ContentHash = contentHash,
                RawJson = data.RawJson,
                SalaryFrom = data.SalaryFrom,
                SalaryTo = data.SalaryTo,
                SalaryCurrency = data.SalaryCurrency,
                CapturedAt = DateTimeOffset.UtcNow,
            });

            logger.LogInformation("Вакансия {ExternalId} обновлена (хэш изменился)", data.ExternalId);
        }

        await db.SaveChangesAsync(ct);
        await cacheService.SetVacancyHashAsync(provider, data.ExternalId, contentHash, ct: ct);

        return (false, isUpdated);
    }

    /// <summary>
    /// Быстрая проверка — изменилась ли вакансия (по кэшу хэша).
    /// </summary>
    public async Task<bool> HasChangedAsync(VacancyData data, ProviderType provider, CancellationToken ct = default)
    {
        var cachedHash = await cacheService.GetVacancyHashAsync(provider, data.ExternalId, ct);
        if (cachedHash is null) return true; // нет в кэше — считаем изменённой

        return cachedHash != ComputeHash(data);
    }

    private static string ComputeHash(VacancyData data)
    {
        var content = $"{data.Title}|{data.CompanyName}|{data.SalaryFrom}|{data.SalaryTo}|{data.SalaryCurrency}|{data.Description}|{data.Experience}|{data.Employment}|{data.Schedule}|{data.Location}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexStringLower(bytes);
    }
}
