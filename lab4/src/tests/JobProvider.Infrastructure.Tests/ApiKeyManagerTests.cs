using FluentAssertions;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.Services;
using JobProvider.Infrastructure.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobProvider.Infrastructure.Tests;

/// <summary>
/// Проверяет ключевые сценарии ротации API-ключей:
///   - выбор доступного ключа по Priority / LastUsedAt,
///   - исключение из выборки ключей на cooldown,
///   - корректное фиксирование usage и cooldown в БД.
/// </summary>
[Collection(PostgresCollection.Name)]
public class ApiKeyManagerTests(PostgresFixture pg)
{
    private const ProviderType Provider = ProviderType.HeadHunter;

    private async Task SeedKeys(AppDbContext db, params ProviderApiKey[] keys)
    {
        // Очищаем ключи от предыдущих тестов, но только этого провайдера,
        // чтобы не мешать параллельным сценариям в других файлах.
        await db.ProviderApiKeys.Where(k => k.Provider == Provider).ExecuteDeleteAsync();
        db.ProviderApiKeys.AddRange(keys);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GetAvailableKey_PrefersHigherPriorityAndLeastRecentlyUsed()
    {
        await using var db = pg.CreateDbContext();
        var high = new ProviderApiKey
        {
            Id = Guid.NewGuid(), Provider = Provider,
            Name = "high", Token = "t1", Priority = 1,
            LastUsedAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        };
        var low = new ProviderApiKey
        {
            Id = Guid.NewGuid(), Provider = Provider,
            Name = "low", Token = "t2", Priority = 10,
            LastUsedAt = null
        };
        await SeedKeys(db, high, low);

        var manager = new ApiKeyManager(db, NullLogger<ApiKeyManager>.Instance);
        var picked = await manager.GetAvailableKeyAsync(Provider);

        picked.Should().NotBeNull();
        picked!.Id.Should().Be(high.Id, "Priority=1 важнее LastUsedAt=null");
    }

    [Fact]
    public async Task GetAvailableKey_SkipsCooldownAndInactiveKeys()
    {
        await using var db = pg.CreateDbContext();
        var inactive = new ProviderApiKey
        {
            Id = Guid.NewGuid(), Provider = Provider,
            Name = "inactive", Token = "t1", Priority = 1, IsActive = false
        };
        var onCooldown = new ProviderApiKey
        {
            Id = Guid.NewGuid(), Provider = Provider,
            Name = "cooldown", Token = "t2", Priority = 2, IsActive = true,
            CooldownUntil = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        var available = new ProviderApiKey
        {
            Id = Guid.NewGuid(), Provider = Provider,
            Name = "available", Token = "t3", Priority = 3, IsActive = true
        };
        await SeedKeys(db, inactive, onCooldown, available);

        var manager = new ApiKeyManager(db, NullLogger<ApiKeyManager>.Instance);
        var picked = await manager.GetAvailableKeyAsync(Provider);

        picked.Should().NotBeNull();
        picked!.Id.Should().Be(available.Id);
    }

    [Fact]
    public async Task SetCooldown_And_RecordUsage_PersistToDatabase()
    {
        await using var db = pg.CreateDbContext();
        var key = new ProviderApiKey
        {
            Id = Guid.NewGuid(), Provider = Provider,
            Name = "k", Token = "t", Priority = 1
        };
        await SeedKeys(db, key);

        var manager = new ApiKeyManager(db, NullLogger<ApiKeyManager>.Instance);

        await manager.RecordUsageAsync(key.Id);
        await manager.SetCooldownAsync(key.Id, TimeSpan.FromMinutes(15));

        // Читаем свежий инстанс из отдельного контекста, чтобы избежать тракинг-кэша.
        await using var verify = pg.CreateDbContext();
        var reloaded = await verify.ProviderApiKeys.FindAsync(key.Id);

        reloaded.Should().NotBeNull();
        reloaded!.CurrentWindowRequests.Should().Be(1);
        reloaded.LastUsedAt.Should().NotBeNull();
        reloaded.CooldownUntil.Should().NotBeNull();
        reloaded.CooldownUntil!.Value.Should().BeAfter(DateTimeOffset.UtcNow.AddMinutes(14));

        // После cooldown ключ больше не должен возвращаться как доступный.
        (await manager.GetAvailableKeyAsync(Provider)).Should().BeNull();
    }
}
