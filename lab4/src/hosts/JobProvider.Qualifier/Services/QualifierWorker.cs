namespace JobProvider.Qualifier.Services;

/// <summary>
/// Фоновый цикл квалификатора: периодически запускает пайплайн квалификации.
/// </summary>
public class QualifierWorker(
    IServiceScopeFactory scopeFactory,
    QualifierOptions options,
    ILogger<QualifierWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Квалификатор запущен, интервал цикла: {Interval}", options.CycleInterval);
        
        
        // TODO: DELETE THIS FUCKING CYCLE
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var qualification = scope.ServiceProvider.GetRequiredService<QualificationService>();
                await qualification.RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка цикла квалификации, повтор через {Interval}", options.CycleInterval);
            }

            try
            {
                await Task.Delay(options.CycleInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}