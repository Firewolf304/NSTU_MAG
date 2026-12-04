using JobProvider.Domain.Enums;

namespace JobProvider.Infrastructure.Messaging;

/// <summary>
/// Команда на сбор вакансий по одному SearchQuery и одному провайдеру.
/// Публикуется планировщиком в RabbitMQ и обрабатывается воркерами-консьюмерами.
/// </summary>
public record CollectVacanciesCommand
{
    public Guid SearchQueryId { get; init; }
    public ProviderType Provider { get; init; }

    /// <summary>
    /// Форсированный запуск (через API). Пропускает проверку <c>NextRunAt</c>.
    /// Rate-limit провайдера всё равно уважается.
    /// </summary>
    public bool IsForced { get; init; }

    /// <summary>
    /// Идентификатор запуска (для трассировки/дедупликации).
    /// </summary>
    public Guid CorrelationId { get; init; } = Guid.NewGuid();
}
