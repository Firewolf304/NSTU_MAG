namespace JobProvider.Domain.Entities;

/// <summary>
/// Зарплатный срез по поисковому запросу (медиана, перцентили).
/// Считается в ClickHouse и используется для нормализации зарплат и отсечения аномалий.
/// </summary>
public class QuerySalaryStats
{
    /// <summary>Версия строки для ReplacingMergeTree.</summary>
    public ulong Version { get; set; }

    public DateTime InsertedAt { get; set; }

    public Guid SearchQueryId { get; set; }

    /// <summary>Доминирующая валюта среза.</summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>Сколько вакансий с зарплатой вошло в срез.</summary>
    public int SampleSize { get; set; }

    /// <summary>Сколько всего активных вакансий в запросе.</summary>
    public int TotalCount { get; set; }

    public decimal Median { get; set; }
    public decimal P5 { get; set; }
    public decimal P95 { get; set; }
    public decimal Min { get; set; }
    public decimal Max { get; set; }
}