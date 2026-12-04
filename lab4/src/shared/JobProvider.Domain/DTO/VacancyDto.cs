namespace JobProvider.Domain.DTO;

public class VacancyDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = null!;
    public string? CompanyName { get; set; }
    public string? Location { get; set; }
    public decimal? SalaryFrom { get; set; }
    public decimal? SalaryTo { get; set; }
    public string? SalaryCurrency { get; set; }
    public string? Url { get; set; }
    public string? Description { get; set; }
    public string? Experience { get; set; }
    public bool IsBlacklist { get; set; }
    public string[] BlacklistReasons { get; set; } = [];
}