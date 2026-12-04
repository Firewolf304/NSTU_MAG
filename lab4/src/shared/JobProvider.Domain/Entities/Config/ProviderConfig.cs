using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities.Config;

public sealed class ProviderConfig
{
    public List<ProviderIntegrationConfig> Integrations { get; init; } = [];
    
}