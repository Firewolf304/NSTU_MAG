using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities;

/// <summary>
/// Факт вакансии в ClickHouse (OLAP). Денормализованная копия <see cref="JobProvider.Domain.Entities.Vacancy"/>
/// из Postgres + результаты квалификации. Используется только хостом Qualifier.
/// </summary>
public class VacancyFact
{
    /// <summary>Версия строки для ReplacingMergeTree (монотонно растёт).</summary>
    public ulong Version { get; set; }

    public DateTime InsertedAt { get; set; }

    public Guid VacancyId { get; set; }
    public Guid SearchQueryId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string? Location { get; set; }
    public string? Url { get; set; }
    public string? Experience { get; set; }
    public string? Employment { get; set; }
    public string? Schedule { get; set; }

    public decimal? SalaryFrom { get; set; }
    public decimal? SalaryTo { get; set; }
    public string? SalaryCurrency { get; set; }

    /// <summary>Нормализованная зарплата (рассчитывается квалификатором).</summary>
    public decimal SalaryNormalized { get; set; }

    public DateTime? PublishedAt { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? LastChangedAt { get; set; }

    public decimal QualityScore { get; set; }
    public decimal TrustScore { get; set; }
    public bool IsBlacklist { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>Битовая маска причин блэклиста (<see cref="BlacklistReason"/>).</summary>
    public long BlacklistReasons { get; set; }
}