using JobProvider.Infrastructure.Services;

namespace JobProvider.Core.Infrastructure;

/// <summary>
/// Лёгкий диспетчер: раз в <c>Scheduler:CheckIntervalSeconds</c> просит
/// <see cref="SearchQueryScheduler"/> опубликовать созревшие команды в RabbitMQ.
/// Сам сбор выполняют консьюмеры MassTransit — этот сервис никогда не «висит»
/// на долгих HTTP-вызовах и не блокирует очередные тики.
/// </summary>
public class Worker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<Worker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var checkInterval = TimeSpan.FromSeconds(configuration.GetValue("Scheduler:CheckIntervalSeconds", 10));
        logger.LogInformation("SchedulerDispatcher стартовал, интервал проверки {Interval}", checkInterval);

        // Небольшая пауза перед первым тиком — даём подняться миграциям/сидированию.
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var scheduler = scope.ServiceProvider.GetRequiredService<SearchQueryScheduler>();
                var published = await scheduler.DispatchDueAsync(stoppingToken);
                if (published > 0)
                    logger.LogInformation("Опубликовано команд в очередь: {Count}", published);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка тика диспетчера");
            }

            await Task.Delay(checkInterval, stoppingToken);
        }
    }
}
