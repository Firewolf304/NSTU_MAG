using JobProvider.Domain.Enums;

namespace JobProvider.Domain.Entities.Config;

public sealed class ProvidersOptions
{
    public Dictionary<ProviderType, ProviderConfig> Providers { get; init; } = [];
}