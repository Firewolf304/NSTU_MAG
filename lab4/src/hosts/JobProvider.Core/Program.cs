using JobProvider.Core.Infrastructure;
using JobProvider.Domain.Entities.Config;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.RateLimiting;
using JobProvider.Infrastructure.Services;
using JobProvider.Provider.Abstract;
using JobProvider.Provider.HeadHunter;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// Явно добавляем переменные окружения как источник конфигурации.
builder.Configuration.AddEnvironmentVariables();

// Инфраструктура: PostgreSQL, Redis, MassTransit(RabbitMQ), rate-limit, сервисы
builder.Services.AddInfrastructure(builder.Configuration);

// Общая декларация доступных интеграций. Конкретный provider получает из неё
// только свою секцию и типизирует Settings в собственный config-класс.
builder.Services
    .AddOptions<ProvidersOptions>()
    .Bind(builder.Configuration.GetRequiredSection("ProviderOptions"))
    .ValidateOnStart();

// Провайдеры вакансий. RateLimitingHandler цепляем в HttpClient провайдера,
// чтобы лимиты работали прозрачно и учитывали активный API-ключ.
builder.Services.AddHttpClient<HeadHunterProvider>()
    .AddHttpMessageHandler<RateLimitingHandler>();
// Typed client создаётся в scope каждого раунда сбора. Singleton здесь недопустим:
// провайдер хранит сессию и изменяет DefaultRequestHeaders своего HttpClient.
builder.Services.AddScoped<IJobProviderStrategy>(sp => sp.GetRequiredService<HeadHunterProvider>());

// Фоновый диспетчер (публикует команды в RabbitMQ).
builder.Services.AddHostedService<Worker>();

// Первичная инициализация БД + сидирование ключей/запросов.
builder.Services.AddHostedService<DatabaseInitializer>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddControllers();
var app = builder.Build();

// Минимальный HTTP API для форс-запуска и наблюдаемости.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();

app.Run();
