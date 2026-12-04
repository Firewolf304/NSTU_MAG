namespace JobProvider.Provider.Abstract.Models;

public record ProviderSession
{
    /// <summary>
    /// ID ключа.
    /// </summary>
    public Guid Id { get; init; }
    
    /// <summary>
    /// Тип сессии (Bearer).
    /// </summary>
    public string? SessionType { get; init; }
    
    /// <summary>
    /// Токен сессии
    /// </summary>
    public string? SessionToken { get; init; }
    
    /// <summary>
    /// Время окончания ключа сессии.
    /// </summary>
    public DateTimeOffset? SessionExpiredIn { get; init; }
}