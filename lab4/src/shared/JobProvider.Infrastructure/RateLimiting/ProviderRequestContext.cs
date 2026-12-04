using JobProvider.Domain.Entities;

namespace JobProvider.Infrastructure.RateLimiting;

/// <summary>
/// Логический контекст запроса к внешнему провайдеру.
/// Хранит текущий <see cref="ProviderApiKey"/> в <see cref="AsyncLocal{T}"/>,
/// благодаря чему <see cref="RateLimitingHandler"/> видит нужный ключ
/// внутри цепочки HTTP-вызовов без явной передачи параметров через API провайдера.
/// </summary>
public class ProviderRequestContext
{
    private static readonly AsyncLocal<ProviderApiKey?> _current = new();

    /// <summary>
    /// Текущий API-ключ логического потока (или null, если не установлен).
    /// </summary>
    public ProviderApiKey? Current
    {
        get => _current.Value;
        set => _current.Value = value;
    }

    /// <summary>
    /// Установить ключ на время выполнения делегата и гарантированно сбросить его.
    /// </summary>
    public async Task RunWithAsync(ProviderApiKey key, Func<Task> action)
    {
        var previous = Current;
        Current = key;
        try
        {
            await action();
        }
        finally
        {
            Current = previous;
        }
    }
}
