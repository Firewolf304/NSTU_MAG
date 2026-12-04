namespace JobProvider.Domain.Entities.Config;

public sealed class ProviderIntegrationConfig
{
    public required string Name { get; init; }  // "habr-apify-primary"
    public required string Kind { get; init; }  // "apify" / "native"
    public bool Enabled { get; init; } = true;
    public int Priority { get; init; } = 0;
    // IConfiguration binder не умеет материализовать JsonElement: он остаётся
    // Undefined и падает при Deserialize. Значения интеграции в appsettings
    // храним как плоский словарь, а конкретный provider типизирует его сам.
    public Dictionary<string, string?> Settings { get; init; } = [];
}