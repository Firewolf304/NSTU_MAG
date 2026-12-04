namespace JobProvider.Provider.Abstract.Models;

/// <summary>
/// Данные вакансии, полученные от провайдера (DTO).
/// Маппится на доменную модель Vacancy.
/// </summary>
public class VacancyData
{
    /// <summary>
    /// Внешний ID на провайдере.
    /// </summary>
    public required string ExternalId { get; set; }

    public required string Title { get; set; }
    public string? CompanyName { get; set; }
    public string? Location { get; set; }
    public decimal? SalaryFrom { get; set; }
    public decimal? SalaryTo { get; set; }
    public string? SalaryCurrency { get; set; }
    public string? Url { get; set; }
    public string? Description { get; set; }
    public string? Experience { get; set; }
    public string? Employment { get; set; }
    public string? Schedule { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>
    /// Сырой JSON ответа от провайдера.
    /// </summary>
    public string? RawJson { get; set; }
}
