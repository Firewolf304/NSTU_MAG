namespace JobProvider.Provider.Abstract.Models;

public record AuthResult
{
    public bool? Error { get; set; }
    public string? SessionToken { get; set; }
    public string? SessionTokenType { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
}