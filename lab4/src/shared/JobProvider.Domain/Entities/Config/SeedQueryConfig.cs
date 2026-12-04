namespace JobProvider.Domain.Entities.Config;

public class SeedQueryConfig
{
    public string Text { get; set; } = "";
    public string? Region { get; set; }
    public int RefreshIntervalMinutes { get; set; } = 30;
    public string[]? BlacklistPhrases { get; set; }
}