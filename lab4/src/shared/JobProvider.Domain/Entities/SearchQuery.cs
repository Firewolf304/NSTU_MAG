namespace JobProvider.Domain.Entities;

/// <summary>
/// Поисковый запрос — то, что пользователь хочет отслеживать.
/// Например: "инженер-программист", "SRE-инженер", "Программист C++".
/// </summary>
public class SearchQuery
{
    public Guid Id { get; set; }

    /// <summary>
    /// Текст запроса.
    /// </summary>
    public required string Text { get; set; }

    /// <summary>
    /// Активен ли запрос для сбора.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Интервал обновления (как часто перезапрашивать).
    /// </summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Регион/город (опционально).
    /// </summary>
    public string? Region { get; set; }

    /// <summary>
    /// Дополнительные параметры фильтрации (JSON).
    /// </summary>
    public string? FilterParametersJson { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// Время последнего фактического старта сбора (используется для аналитики).
    /// </summary>
    public DateTimeOffset? LastRunAt { get; set; }

    /// <summary>
    /// Момент, когда должен произойти следующий сбор.
    /// Планировщик берёт только запросы с <c>NextRunAt &lt;= now</c>.
    /// При создании ставится с jitter'ом, чтобы избежать «пачки» на старте.
    /// </summary>
    public DateTimeOffset NextRunAt { get; set; } = DateTimeOffset.UtcNow;

    // Навигация
    public ICollection<CollectionRun> CollectionRuns { get; set; } = [];

    /// <summary>
    /// Чёрный список фраз, применяемый только при квалификации вакансий этого запроса.
    /// Изначально пустой.
    /// </summary>
    public ICollection<SearchQueryBlacklistPhrase> BlacklistPhrases { get; set; } = [];
}

