using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities;

/// <summary>
/// API-ключ провайдера — хранит токен и его лимиты.
/// Поддержка нескольких ключей для ротации.
/// </summary>
public class ProviderApiKey
{
    public Guid Id { get; set; }

    public ProviderType Provider { get; set; }

    /// <summary>
    /// Название/метка ключа (для удобства).
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    /// Сам токен / API-ключ (для провайдеров с простой авторизацией).
    /// </summary>
    public required string Token { get; set; }
    
    /// <summary>
    /// Булево активности сессии на ключ.
    /// </summary>
    public bool IsSessionActive { get; set; }
    
    /// <summary>
    /// Сам ключ сессии.
    /// </summary>
    public string? SessionToken { get; set; }
    
    /// <summary>
    /// Тип ключа сессии.
    /// </summary>
    public string? SessionTokenType { get; set; }
    
    /// <summary>
    /// Время окончания ключа сессии.
    /// </summary>
    public DateTimeOffset? SessionExpiredIn { get; set; }
    
    /// <summary>
    /// Client ID для OAuth-авторизации (например, HH).
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    /// Client Secret для OAuth-авторизации (например, HH).
    /// </summary>
    public string? ClientSecret { get; set; }
    
    /// <summary>
    /// Client Redirect URI для OAuth-авторизации.
    /// </summary>
    public string? RedirectURI { get; init; }
    
    /// <summary>
    /// Client Username для OAuth-авторизации.
    /// </summary>
    public string? Username { get; init; }
    
    /// <summary>
    /// Client Password для OAuth-авторизации.
    /// </summary>
    public string? Password { get; init; }

    /// <summary>
    /// User-Agent для запросов к API провайдера.
    /// </summary>
    public string? UserAgent { get; set; }

    /// <summary>
    /// Активен ли ключ.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Максимум запросов в секунду.
    /// </summary>
    public int? MaxRequestsPerSecond { get; set; }

    /// <summary>
    /// Максимум запросов в минуту.
    /// </summary>
    public int? MaxRequestsPerMinute { get; set; }

    /// <summary>
    /// Текущее число запросов в текущем окне.
    /// (Используется in-memory / Redis, здесь для полноты.)
    /// </summary>
    public int CurrentWindowRequests { get; set; }

    /// <summary>
    /// Время последнего использования.
    /// </summary>
    public DateTimeOffset? LastUsedAt { get; set; }

    /// <summary>
    /// Время, когда ключ был заблокирован (rate limit exceeded).
    /// </summary>
    public DateTimeOffset? CooldownUntil { get; set; }

    /// <summary>
    /// Приоритет (чем меньше — тем предпочтительнее).
    /// </summary>
    public int Priority { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
