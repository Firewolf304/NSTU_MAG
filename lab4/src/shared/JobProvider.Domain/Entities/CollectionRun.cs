using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities;

/// <summary>
/// Раунд сбора данных — одна итерация сбора вакансий по запросу.
/// </summary>
public class CollectionRun
{
    public Guid Id { get; set; }

    public Guid SearchQueryId { get; set; }
    public SearchQuery SearchQuery { get; set; } = null!;

    /// <summary>
    /// Провайдер, с которого собирались данные.
    /// </summary>
    public ProviderType Provider { get; set; }

    public CollectionStatus Status { get; set; } = CollectionStatus.Pending;

    /// <summary>
    /// Запущен ли раунд принудительно (форс через API).
    /// </summary>
    public bool IsForced { get; set; }


    /// <summary>
    /// Общее кол-во найденных ID вакансий.
    /// </summary>
    public int TotalFound { get; set; }

    /// <summary>
    /// Кол-во успешно загруженных вакансий.
    /// </summary>
    public int Fetched { get; set; }

    /// <summary>
    /// Кол-во новых вакансий.
    /// </summary>
    public int NewVacancies { get; set; }

    /// <summary>
    /// Кол-во обновлённых вакансий (изменился хэш).
    /// </summary>
    public int UpdatedVacancies { get; set; }

    /// <summary>
    /// Кол-во ошибок при загрузке.
    /// </summary>
    public int Errors { get; set; }

    /// <summary>
    /// Сообщение об ошибке (если есть).
    /// </summary>
    public string? ErrorMessage { get; set; }

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }

    // Навигация
    public ICollection<VacancySnapshot> Snapshots { get; set; } = [];
}
