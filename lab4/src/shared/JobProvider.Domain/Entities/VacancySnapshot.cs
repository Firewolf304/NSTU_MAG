namespace JobProvider.Domain.Entities;

/// <summary>
/// Снимок вакансии — фиксирует состояние вакансии в определённый момент.
/// Используется для отслеживания изменений (зарплата, описание и т.д.).
/// </summary>
public class VacancySnapshot
{
    public Guid Id { get; set; }

    public Guid VacancyId { get; set; }
    public Vacancy Vacancy { get; set; } = null!;

    public Guid? CollectionRunId { get; set; }
    public CollectionRun? CollectionRun { get; set; }

    /// <summary>
    /// Хэш содержимого на момент снимка.
    /// </summary>
    public required string ContentHash { get; set; }

    /// <summary>
    /// Сырой JSON данных на момент снимка.
    /// </summary>
    public string? RawJson { get; set; }

    /// <summary>
    /// Зарплата от на момент снимка.
    /// </summary>
    public decimal? SalaryFrom { get; set; }

    /// <summary>
    /// Зарплата до на момент снимка.
    /// </summary>
    public decimal? SalaryTo { get; set; }

    public string? SalaryCurrency { get; set; }

    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
}
