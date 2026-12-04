namespace JobProvider.Provider.Abstract.Models;

/// <summary>
/// Учётные данные провайдера для авторизации.
/// Разные провайдеры используют разные комбинации полей.
/// </summary>
public record ProviderCredentials
{
    /// <summary>
    /// ID ключа в системе (для менеджера ключей).
    /// </summary>
    public Guid Id { get; init; }
    
    /// <summary>
    /// Готовый API-токен (для провайдеров с простой авторизацией по ключу).
    /// </summary>
    public string? Token { get; init; }

    /// <summary>
    /// Client ID для OAuth-авторизации.
    /// </summary>
    public string? ClientId { get; init; }
    
    /// <summary>
    /// Client Redirect URI для OAuth-авторизации.
    /// </summary>
    public string? RedirectURI { get; init; }

    /// <summary>
    /// Client Secret для OAuth-авторизации.
    /// </summary>
    public string? ClientSecret { get; init; }
    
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
    public string? UserAgent { get; init; }
    
    /// <summary>
    /// Истечение срока действия ключа к API провайдера.
    /// </summary>
    public DateTimeOffset? Expires { get; init; }
}
