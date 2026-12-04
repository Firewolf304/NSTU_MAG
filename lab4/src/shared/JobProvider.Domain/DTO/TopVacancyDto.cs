namespace JobProvider.Domain.DTO;

public record TopVacancyDto(Guid VacancyId,
    string Title,
    string? CompanyName,
    string? Location,
    decimal SalaryNormalized,
    string? SalaryCurrency,
    string? Url,
    decimal QualityScore,
    decimal TrustScore);