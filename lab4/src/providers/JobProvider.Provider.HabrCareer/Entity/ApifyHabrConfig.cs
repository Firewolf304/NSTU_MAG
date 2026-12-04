namespace JobProvider.Provider.HabrCareer.Entity;

public class ApifyHabrConfig
{
    public required string ActorId { get; init; }
    public required string ActorVersion { get; init; }
    public int MaxItems { get; init; } = 100;
    public int RunTimeoutSeconds { get; init; } = 180;
}