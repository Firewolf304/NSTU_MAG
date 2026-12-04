using ClickHouse.EntityFrameworkCore.Extensions;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Domain.Entities;
using JobProvider.Qualifier.Services;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ── Настройки квалификатора ──────────────────────────────────
var options = new QualifierOptions();
builder.Configuration.GetSection(QualifierOptions.SectionName).Bind(options);

builder.Services.AddSingleton(options);
builder.Services.AddSerilog((services, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// ── PostgreSQL: источник истины (сущности ядра) ──────────────
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));

// ── ClickHouse: аналитические факты ──────────────────────────
builder.Services.AddDbContext<ClickHouseDbContext>(o =>
    o.UseClickHouse(builder.Configuration.GetConnectionString("ClickHouse")));

// ── Сервисы квалификации ─────────────────────────────────────
builder.Services.AddScoped<VacancyScoringService>();
builder.Services.AddScoped<QualificationService>();
builder.Services.AddScoped<TopVacanciesService>();

// ── Фоновый цикл ─────────────────────────────────────────────
builder.Services.AddHostedService<QualifierWorker>();

var app = builder.Build();

// Инициализация схемы ClickHouse при старте.
using (var scope = app.Services.CreateScope())
{
    var chDb = scope.ServiceProvider.GetRequiredService<ClickHouseDbContext>();
    await ClickHouseSchemaInitializer.InitializeAsync(chDb);
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Топ-N подходящих вакансий по запросу — «без говна».
app.MapGet("/search-queries/{id:guid}/top", async (
    Guid id, TopVacanciesService top, CancellationToken ct) =>
{
    var result = await top.GetTopAsync(id, ct);
    return result.Count == 0 ? Results.NotFound() : Results.Ok(result);
});

app.Run();