using System.Collections.Concurrent;
using FluentAssertions;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Messaging;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.Services;
using JobProvider.Infrastructure.Tests.Fixtures;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobProvider.Infrastructure.Tests;

/// <summary>
/// Тесты планировщика: правильный отбор «созревших» запросов, сдвиг NextRunAt,
/// idempotency при параллельном запуске нескольких инстансов.
/// </summary>
[Collection(PostgresCollection.Name)]
public class SearchQuerySchedulerTests(PostgresFixture pg)
{
    /// <summary>
    /// Минимальный fake IPublishEndpoint, собирающий опубликованные команды.
    /// Проще, чем поднимать RabbitMQ или InMemoryTestHarness ради двух assertion'ов.
    /// </summary>
    private sealed class CapturingPublishEndpoint : IPublishEndpoint
    {
        public ConcurrentBag<CollectVacanciesCommand> Published { get; } = [];

        public Task Publish<T>(T message, CancellationToken ct = default) where T : class
        {
            if (message is CollectVacanciesCommand cmd) Published.Add(cmd);
            return Task.CompletedTask;
        }

        public Task Publish<T>(T message, IPipe<PublishContext<T>> pipe, CancellationToken ct = default) where T : class
            => Publish(message, ct);

        public Task Publish<T>(T message, IPipe<PublishContext> pipe, CancellationToken ct = default) where T : class
            => Publish(message, ct);

        public Task Publish(object message, CancellationToken ct = default) => Publish((dynamic)message, ct);
        public Task Publish(object message, Type messageType, CancellationToken ct = default) => Publish((dynamic)message, ct);
        public Task Publish(object message, IPipe<PublishContext> pipe, CancellationToken ct = default) => Publish((dynamic)message, ct);
        public Task Publish(object message, Type messageType, IPipe<PublishContext> pipe, CancellationToken ct = default) => Publish((dynamic)message, ct);
        public Task Publish<T>(object values, CancellationToken ct = default) where T : class => Task.CompletedTask;
        public Task Publish<T>(object values, IPipe<PublishContext<T>> pipe, CancellationToken ct = default) where T : class => Task.CompletedTask;
        public Task Publish<T>(object values, IPipe<PublishContext> pipe, CancellationToken ct = default) where T : class => Task.CompletedTask;

        public ConnectHandle ConnectPublishObserver(IPublishObserver observer) =>
            throw new NotSupportedException();
    }

    private static IConfiguration BuildConfig(params string[] providers) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(providers
                .Select((p, i) => new KeyValuePair<string, string?>($"ActiveProviders:{i}", p)))
            .Build();

    [Fact]
    public async Task DispatchDue_PublishesCommand_AndAdvancesNextRunAt()
    {
        await using var db = pg.CreateDbContext();
        // Изоляция: чистим только SearchQueries, которые могли остаться от других тестов.
        await db.SearchQueries.ExecuteDeleteAsync();

        var due = new SearchQuery
        {
            Id = Guid.NewGuid(),
            Text = "backend .NET",
            IsActive = true,
            RefreshInterval = TimeSpan.FromMinutes(30),
            NextRunAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        };
        var notDue = new SearchQuery
        {
            Id = Guid.NewGuid(),
            Text = "future",
            IsActive = true,
            RefreshInterval = TimeSpan.FromMinutes(30),
            NextRunAt = DateTimeOffset.UtcNow.AddHours(1)
        };
        db.SearchQueries.AddRange(due, notDue);
        await db.SaveChangesAsync();

        var publisher = new CapturingPublishEndpoint();
        var scheduler = new SearchQueryScheduler(
            db, publisher, BuildConfig("HeadHunter", "GlassDoor"),
            NullLogger<SearchQueryScheduler>.Instance);

        var published = await scheduler.DispatchDueAsync();

        published.Should().Be(2, "один запрос созрел, два активных провайдера");
        publisher.Published.Should().OnlyContain(c => c.SearchQueryId == due.Id);
        publisher.Published.Select(c => c.Provider).Should()
            .BeEquivalentTo(new[] { ProviderType.HeadHunter, ProviderType.GlassDoor });

        // NextRunAt сдвинут в будущее, notDue не тронут.
        await using var verify = pg.CreateDbContext();
        var reloadedDue = await verify.SearchQueries.FindAsync(due.Id);
        reloadedDue!.NextRunAt.Should().BeAfter(DateTimeOffset.UtcNow);

        var reloadedNotDue = await verify.SearchQueries.FindAsync(notDue.Id);
        reloadedNotDue!.NextRunAt.Should().BeCloseTo(notDue.NextRunAt, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task DispatchDue_ConcurrentSchedulers_DoNotDoublePublish()
    {
        await using var db = pg.CreateDbContext();
        await db.SearchQueries.ExecuteDeleteAsync();

        var due = new SearchQuery
        {
            Id = Guid.NewGuid(),
            Text = "sre",
            IsActive = true,
            RefreshInterval = TimeSpan.FromMinutes(30),
            NextRunAt = DateTimeOffset.UtcNow.AddMinutes(-5)
        };
        db.SearchQueries.Add(due);
        await db.SaveChangesAsync();

        // Два независимых scheduler-инстанса (симуляция двух реплик Core-хоста),
        // каждый со своим DbContext и своим publisher.
        var config = BuildConfig("HeadHunter");

        async Task<int> RunOne()
        {
            await using var localDb = pg.CreateDbContext();
            var pub = new CapturingPublishEndpoint();
            var sched = new SearchQueryScheduler(localDb, pub, config,
                NullLogger<SearchQueryScheduler>.Instance);
            var n = await sched.DispatchDueAsync();
            return n;
        }

        var results = await Task.WhenAll(RunOne(), RunOne(), RunOne());

        results.Sum().Should().Be(1,
            "атомарный UPDATE ... WHERE NextRunAt <= now должен захватить запрос ровно один раз");
    }
}
