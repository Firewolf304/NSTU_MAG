namespace JobProvider.Domain.Entities.Config;

public class ProviderKeyConfig
{
    public string Provider { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Token { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? Username { get; set; } = "";
    public string? Password { get; set; } = "";
    public string? UserAgent { get; set; }
    public int? MaxRequestsPerSecond { get; set; }
    public int? MaxRequestsPerMinute { get; set; }
    public int Priority { get; set; }
    public bool Active = true;
}