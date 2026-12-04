using JobProvider.Infrastructure.Messaging;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.RateLimiting;
using JobProvider.Infrastructure.Services;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobProvider.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // PostgreSQL
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("Postgres"),
                npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        // Redis
        var redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrEmpty(redisConnection))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = "JobProvider:";
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        // Rate-limiting: singleton реестр + scoped контекст текущего ключа
        // и DelegatingHandler для HttpClient провайдеров.
        services.AddSingleton<ProviderRateLimiterRegistry>();
        services.AddScoped<ProviderRequestContext>();
        services.AddTransient<RateLimitingHandler>();

        // Инфраструктурные сервисы
        services.AddScoped<ApiKeyManager>();
        services.AddScoped<VacancyCacheService>();
        services.AddScoped<VacancyRepository>();
        services.AddScoped<AuditService>();
        services.AddScoped<SearchQueryScheduler>();
        services.AddSingleton<CollectionOrchestrator>();

        // MassTransit + RabbitMQ
        var rabbit = configuration.GetSection("RabbitMq");
        var host = rabbit["Host"] ?? "localhost";
        var vhost = rabbit["VHost"] ?? "/";
        var user = rabbit["Username"] ?? "guest";
        var pass = rabbit["Password"] ?? "guest";

        services.AddMassTransit(x =>
        {
            x.AddConsumer<CollectVacanciesConsumer, CollectVacanciesConsumerDefinition>();

            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(host, vhost, h =>
                {
                    h.Username(user);
                    h.Password(pass);
                });

                cfg.ConfigureEndpoints(ctx);
            });
        });

        return services;
    }
}
