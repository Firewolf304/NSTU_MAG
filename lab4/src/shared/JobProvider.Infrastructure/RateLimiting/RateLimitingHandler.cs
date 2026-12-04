using Microsoft.Extensions.Logging;

namespace JobProvider.Infrastructure.RateLimiting;

/// <summary>
/// HTTP <see cref="DelegatingHandler"/>, который перед каждым исходящим запросом
/// ждёт слот в rate-limiter'е активного API-ключа (см. <see cref="ProviderRequestContext"/>).
/// Работает прозрачно для провайдеров — им не нужно знать про лимиты.
/// </summary>
public class RateLimitingHandler(
    ProviderRateLimiterRegistry registry,
    ProviderRequestContext context,
    ILogger<RateLimitingHandler> logger) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = context.Current;
        if (key is not null)
        {
            await registry.WaitAsync(key, cancellationToken);
        }
        else
        {
            logger.LogDebug("RateLimitingHandler: нет активного API-ключа в контексте — запрос идёт без лимита");
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
