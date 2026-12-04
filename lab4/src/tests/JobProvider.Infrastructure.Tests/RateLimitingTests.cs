using System.Diagnostics;
using System.Net;
using FluentAssertions;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobProvider.Infrastructure.Tests;

/// <summary>
/// Юнит-тесты rate-limiter'а и HTTP-хендлера. Postgres не нужен —
/// проверяем общий per-key лимит и цепочку DelegatingHandler'ов напрямую.
/// </summary>
public class RateLimitingTests
{
    private static ProviderApiKey MakeKey(int perSecond = 1, int perMinute = 60) => new()
    {
        Id = Guid.NewGuid(),
        Provider = ProviderType.HeadHunter,
        Name = "test", Token = "t",
        MaxRequestsPerSecond = perSecond,
        MaxRequestsPerMinute = perMinute
    };

    [Fact]
    public async Task Registry_SharesPerSecondLimit_BetweenParallelRequestsForSameKey()
    {
        var registry = new ProviderRateLimiterRegistry();
        var key = MakeKey(perSecond: 1);
        var sw = Stopwatch.StartNew();

        var completedAt = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            await registry.WaitAsync(key);
            return sw.Elapsed;
        }));

        var ordered = completedAt.Order().ToArray();
        ordered[0].Should().BeLessThan(TimeSpan.FromMilliseconds(250));
        ordered[1].Should().BeGreaterThan(TimeSpan.FromMilliseconds(700),
            "все параллельные обработчики используют один RPS-лимитер ключа");
        ordered[2].Should().BeGreaterThan(TimeSpan.FromMilliseconds(1700),
            "третий запрос должен ждать второй такт лимита");
    }

    /// <summary>
    /// Fake inner handler — не ходит по сети, просто возвращает 200.
    /// </summary>
    private sealed class OkHandler : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            CallCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    [Fact]
    public async Task RateLimitingHandler_WaitsForSlot_WhenContextHasKey()
    {
        var registry = new ProviderRateLimiterRegistry();
        var context = new ProviderRequestContext();
        var key = MakeKey(perSecond: 1);
        context.Current = key;

        // Занимаем единственный токен текущего секундного интервала.
        await registry.WaitAsync(key);

        var inner = new OkHandler();
        var handler = new RateLimitingHandler(registry, context,
            NullLogger<RateLimitingHandler>.Instance)
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(handler);
        var sw = Stopwatch.StartNew();
        var response = await client.GetAsync("http://localhost/does-not-matter");
        sw.Stop();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.CallCount.Should().Be(1);
        sw.Elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(700),
            "при 1 req/sec и занятом токене следующий запрос ждёт следующий такт");
    }

    [Fact]
    public async Task RateLimitingHandler_SkipsThrottling_WhenContextEmpty()
    {
        var registry = new ProviderRateLimiterRegistry();
        var context = new ProviderRequestContext(); // Current = null

        var inner = new OkHandler();
        var handler = new RateLimitingHandler(registry, context,
            NullLogger<RateLimitingHandler>.Instance)
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(handler);
        var sw = Stopwatch.StartNew();
        // 5 запросов без ключа — все проходят без задержек (нет ассоциированного лимитера).
        for (var i = 0; i < 5; i++)
            await client.GetAsync("http://localhost/x");
        sw.Stop();

        inner.CallCount.Should().Be(5);
        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1),
            "без ProviderRequestContext.Current handler не должен вносить задержку");
    }
}
