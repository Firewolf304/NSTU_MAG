namespace JobProvider.Domain.Entities;

/// <summary>
/// Фраза, по которой вакансии исключаются только для одного поискового запроса.
/// </summary>
public class SearchQueryBlacklistPhrase
{
    public Guid Id { get; set; }

    public required Guid SearchQueryId { get; set; }

    /// <summary>Фраза для регистронезависимого поиска в заголовке и описании вакансии.</summary>
    public required string Phrase { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public SearchQuery SearchQuery { get; set; } = null!;
}