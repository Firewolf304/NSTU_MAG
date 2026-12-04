using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities;

/// <summary>
/// Вакансия — основная сущность, хранящая данные о работе.
/// </summary>
public class Vacancy
{
    public Guid Id { get; set; }
    
    /// <summary>
    /// Query ID запроса.
    /// </summary>
    public required Guid SearchQueryId { get; set; }

    /// <summary>
    /// Внешний ID вакансии у провайдера (напр. "12345678" у hh.ru).
    /// </summary>
    public required string ExternalId { get; set; }

    /// <summary>
    /// Провайдер, откуда получена вакансия.
    /// </summary>
    public ProviderType Provider { get; set; }

    /// <summary>
    /// Название вакансии.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    /// Название компании.
    /// </summary>
    public string? CompanyName { get; set; }

    /// <summary>
    /// Город / локация.
    /// </summary>
    public string? Location { get; set; }

    /// <summary>
    /// Зарплата от.
    /// </summary>
    public decimal? SalaryFrom { get; set; }

    /// <summary>
    /// Зарплата до.
    /// </summary>
    public decimal? SalaryTo { get; set; }

    /// <summary>
    /// Валюта зарплаты.
    /// </summary>
    public string? SalaryCurrency { get; set; }

    /// <summary>
    /// URL вакансии на провайдере.
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// Описание (краткое или полное).
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Необходимый опыт.
    /// </summary>
    public string? Experience { get; set; }

    /// <summary>
    /// Тип занятости (полная, частичная и т.д.).
    /// </summary>
    public string? Employment { get; set; }

    /// <summary>
    /// Расписание работы.
    /// </summary>
    public string? Schedule { get; set; }

    /// <summary>
    /// Дата публикации на провайдере.
    /// </summary>
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>
    /// Сырой JSON ответа провайдера (для гибкости).
    /// </summary>
    public string? RawJson { get; set; }

    /// <summary>
    /// Хэш содержимого — для обнаружения изменений.
    /// </summary>
    public string? ContentHash { get; set; }

    public DateTimeOffset FirstSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastChangedAt { get; set; }

    // Навигация
    public ICollection<VacancySnapshot> Snapshots { get; set; } = [];
    
    // Далее аналитические данные
    
    /// <summary>
    /// Дробное значение качества вакансии (соотношение, что правильно нашло, а не мусор)
    /// </summary>
    public decimal QualityScore { get; set; }
    
    /// <summary>
    /// Дробное значение доверия к вакансии (мусорные вакансии, что очень часто удаляются/обновляются)
    /// </summary>
    public decimal TrustScore { get; set; }
    
    /// <summary>
    /// Вакансия в черном списке обработки
    /// </summary>
    public BlacklistReason BlacklistReason { get; set; } = BlacklistReason.None;

    /// <summary>
    /// Вакансия в черном списке обработки
    /// </summary>
    public bool IsBlacklist { get; set; } = false;
    
    /// <summary>
    /// Вакансия в удалена полностью из обработки
    /// </summary>
    public bool IsDeleted { get; set; } = false;
    
    /// <summary>
    /// Нормализованные данные
    /// </summary>
    public decimal SalaryNormalized {get; set;}
}
