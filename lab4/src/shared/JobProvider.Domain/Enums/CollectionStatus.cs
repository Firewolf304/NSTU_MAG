namespace JobProvider.Domain.Enums;

/// <summary>
/// Статус раунда сбора данных.
/// </summary>
public enum CollectionStatus
{
    Pending = 0,
    Running = 1,
    Completed = 2,
    PartiallyCompleted = 3,
    Failed = 4,
    Cancelled = 5,
}
