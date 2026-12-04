using JobProvider.Domain.Enums;

namespace JobProvider.Domain.DTO;

public sealed record ActiveRunsDTO(Guid RunsSearchQueryId, ProviderType RunsProvider);