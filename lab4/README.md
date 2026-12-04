# JobProvider

Service for collecting and ranking top job vacancies from multiple providers (hh.ru, superjob, etc.).

---

## Overview

JobProvider — модульный монорепозиторий на .NET, состоящий из нескольких hosts, общих shared-библиотек и pluggable providers. Задача сервиса — периодически собирать вакансии из внешних источников, нормализовать их, обогащать аналитическими метриками (quality score, trust score, salary stats) и отдавать по запросу топ-N наиболее релевантных «чистых» вакансий.

Ключевые принципы:

- **Provider-agnostic core** — новый источник добавляется как отдельный проект с реализацией `IJobProviderStrategy`.
- **OLTP + OLAP разделение** — Postgres хранит canonical-данные, ClickHouse отвечает за аналитику и агрегаты.
- **Message-driven collection** — RabbitMQ разделяет scheduler и collectors, обеспечивает back-pressure и survives рестарты.
- **Rate limiting per provider** — каждый провайдер имеет собственный лимитер с учётом активных API-ключей.
- **Idempotent collection** — по `(Provider, ExternalId)` unique key, с историей изменений через `VacancySnapshot`.

---

## Architecture

### Storage layer

| Component | Role | Notes |
|---|---|---|
| **Postgres** | OLTP / source of truth | `SearchQueries`, `Vacancies`, `VacancySnapshots`, `CollectionRuns`, `ProviderApiKeys`, `AuditLog` |
| **ClickHouse** | OLAP / analytics | Aggregated stats, quality scoring backing, precomputed top-N indices |
| **RabbitMQ** | Message broker | Scheduler → Collector commands, domain events between hosts |
| **Redis** *(optional)* | Cache | Hot query results, rate-limit counters |

### Postgres layout

```
Postgres (jobs_db)
├── SearchQueries      — активные поисковые запросы (что и как собирать)
├── Vacancies          — canonical vacancy state (+ QualityScore, TrustScore, IsBlacklist, IsDeleted, BlacklistReason)
├── VacancySnapshots   — history of vacancy state per CollectionRun
├── CollectionRuns     — audit log of scheduler executions
├── ProviderApiKeys    — encrypted credentials pool per provider
└── AuditLog           — system-wide event log
```

### ClickHouse layout

```
ClickHouse (jobs_olap)
├── vacancies_raw       — ReplacingMergeTree ORDER BY (Provider, ExternalId)
├── mv_salary_stats     — AggregatingMergeTree: median, q1, q3, n по (profession, grade, city, currency)
├── mv_employer_stats   — vacancy count, repost frequency, duplicates по работодателю
└── mv_quality_scores   — precomputed QualityScore backing для быстрого top-N
```

ETL Postgres → ClickHouse на старте реализуется через **batch export** (HostedService, N минут). При росте нагрузки — переход на **outbox pattern** или **Debezium CDC + Kafka**.

---

## Hosts

Каждый host — отдельный процесс, скалируется независимо.

| Host | Responsibility |
|---|---|
| **JobProvider.Core** | HTTP API, query scheduler, collection orchestrator, top-N ranker |
| **JobProvider.Qualifier** | Background worker: quality scoring, trust scoring, blacklist rules, salary imputation, stale detection |

### Core

- `SearchQueryScheduler` — периодически публикует `CollectVacanciesCommand` в RabbitMQ на основании активных `SearchQuery`.
- `CollectVacanciesConsumer` — принимает команду, вызывает соответствующий провайдер через `CollectionOrchestrator`, пишет результат в Postgres.
- `CollectionOrchestrator` — координирует вызов провайдера с учётом rate-limit, api-key rotation, retry/backoff.
- `VacancyRepository` — доступ к canonical-данным, upsert по `(Provider, ExternalId)`, поддержка `VacancySnapshot`.
- `IApiKeyManager` — round-robin по активным ключам провайдера, деактивация битых.

### Qualifier

Отдельный host, изолирован от hot-path запросов. Работает батчами по расписанию:

- **BlacklistRules** — набор `IBlacklistRule` (short description, empty company, stop-phrases, duplicate content, frequent repost, anomalous salary, ...), объединяются через `BlacklistReason` flags.
- **SalaryNormalizer** — считает медиану / IQR по срезу `(profession, grade, city, currency)` из ClickHouse, проставляет `SalaryNormalized` + флаг imputed для вакансий без указанной зарплаты.
- **TrustScorer** — вычисляет `TrustScore` работодателя (возраст, частота публикаций, доля дублей).
- **QualityScorer** — итоговый композитный скор на основе полноты полей, свежести, trust score, отсутствия blacklist-причин.
- **StaleDetector** — вакансии, не встреченные в N последних `CollectionRun` соответствующего провайдера, помечаются `IsDeleted=true` (soft-delete, hard-delete не делается для аналитической истории).

---

## Providers

Каждый провайдер = отдельный сабпроект, реализующий `IJobProviderStrategy`:

```
JobProvider.Provider.Abstract    — интерфейсы и DTO (VacancyData, VacancySearchResult, ProviderSession, AuthResult)
JobProvider.Provider.HeadHunter  — реализация для hh.ru
```

Провайдер получает `HttpClient` с уже сконфигурированным `RateLimitingHandler`, `ProviderCredentials` из `ApiKeyManager`, возвращает нормализованный `VacancyData`.

Добавление нового источника:

1. Создать `JobProvider.Provider.<Name>` project.
2. Реализовать `IJobProviderStrategy` (search, get by id, auth).
3. Зарегистрировать в DI: `services.AddJobProvider<XProvider>(ProviderType.X)`.
4. Добавить `ProviderType` enum value и (опционально) специфичные rate-limit настройки.

---

## Rate limiting

- `ProviderRateLimiterRegistry` — по одному лимитеру на `ProviderType`, конфигурируется из `appsettings`.
- `RateLimitingHandler` — `DelegatingHandler` на `HttpClient`, применяет лимит per-request с учётом `ProviderRequestContext` (какой API key используется).
- При 429 / rate-limit response — backoff и rotation активного ключа через `ApiKeyManager`.

---

## Ranking / Top-N

Онлайновый запрос топа не считает скоры на лету. Всё предвычислено Qualifier'ом:

```sql
SELECT ...
FROM   "Vacancies"
WHERE  "IsBlacklist" = false
  AND  "IsDeleted"   = false
  AND  "QualityScore" > @threshold
  AND  "SearchQueryId" = @queryId
ORDER  BY relevance(query) * "QualityScore" * "TrustScore" DESC
LIMIT  3;
```

Релевантность к тексту запроса — Postgres `tsvector` + `ts_rank`. Для сложных случаев (semantic matching резюме ↔ вакансия) в будущем возможен отдельный сервис на Python + sentence-transformers, вызываемый по gRPC — но только при реальной необходимости, не на старте.

---

## Repo layout

```
src/
├── hosts/
│   ├── JobProvider.Core/          — API host, scheduler, orchestrator
│   └── JobProvider.Qualifier/     — background analytics worker
├── providers/
│   ├── JobProvider.Provider.Abstract/    — provider contracts
│   ├── JobProvider.Provider.HabrCareer/  — career.habr.com implementation
│   └── JobProvider.Provider.HeadHunter/  — hh.ru implementation
└── shared/
    ├── JobProvider.Domain/           — entities, enums, domain logic
    └── JobProvider.Infrastructure/   — EF Core, RabbitMQ, rate limiting, services
```

---

## Tech stack

- **.NET 10** — hosts and libraries
- **EF Core 10** + **Npgsql** — Postgres access, migrations
- **MassTransit** + **RabbitMQ** — message broker abstraction
- **ClickHouse.Client** — analytics DB access
- **Serilog** — structured logging
- **Docker / docker-compose** — local dev environment

---

## Local development

```bash
# infra (now not working)
docker compose -f docker/docker-compose.yml up -d

# migrations
dotnet ef database update \
   --project src/shared/JobProvider.Infrastructure/JobProvider.Infrastructure.csproj \
  --startup-project src/hosts/JobProvider.Core/JobProvider.Core.csproj


# run core
dotnet run --project src/hosts/JobProvider.Core

# run qualifier
dotnet run --project src/hosts/JobProvider.Qualifier/JobProvider.Qualifier
```

---

## HTTP API
Core по умолчанию слушает адрес, заданный в `launchSettings/ASPNETCORE_URLS`, либо заданный в параметрах `Kestrel`

| Method | Endpoint | Desc                                                          |
|--------|---|---------------------------------------------------------------|
| `GET`  | `/health` | Проверка доступности Core или Qualifier.                      |
| `GET`  | `/search-queries` | Список запросов вместе с `blacklistPhrases`.                  |
| `PUT`  | `/search-queries/{id}/blacklist` | Полностью заменить локальный чёрный список.                   |
| `POST` | `/search-queries/{id}/force?provider=HeadHunter` | Немедленно поставить сбор в очередь; `provider` необязателен. |
| `GET`  | `/vacancies/{id}` | Каноническая запись вакансии.                                 |
| `GET`  | `/vacancies/{id}/pretty` | DTO вакансии с читаемым списком причин чёрного списка.        |
| `GET`  | `/search-queries/{id}/top` | Top-N вакансий из ClickHouse; endpoint Qualifier.             |
Example : 
```bash
curl -X PUT http://localhost:5000/search-queries/<query-id>/blacklist \
  -H 'Content-Type: application/json' \
  -d '{"phrases":["химик", "преподаватель"]}'
```


---

## Roadmap

- [x] Provider abstraction + hh.ru implementation
- [x] Scheduler + RabbitMQ-based collection pipeline
- [x] Rate limiting + API key rotation
- [x] Qualifier fields in `Vacancy` (QualityScore, TrustScore, BlacklistReason, IsDeleted, SalaryNormalized)
- [x] ClickHouse integration + `vacancies_raw` schema
- [x] Batch ETL Postgres → ClickHouse
- [x] `IBlacklistRule` set + `QualificationWorker` в Qualifier host
- [x] Refactoring `JobProvider.Qualifier` to config-file blacklist + refactoring CH to model-view (instead of RawSql)
- [x] Update `JobProvider.Infrastructure.RateLimiting`: add request peer minute + fixing data race
- [ ] Add `JobProvider.Provider.HabrCareer` provider
- [ ] Create user browser emulator (frontend) for `JobProvider.Provider.HabrCareer` provider
- [ ] Scheduler `JobProvider.Qualifier` to RabbitMQ-based (no while cycle)
- [ ] Create linar-analytics service (mb neuro on F#/Python/JS etc)
- [ ] Materialized views для salary/employer stats в CH
- [ ] Top-N ranking endpoint в Core API
- [ ] Партиционирование `Vacancies` по `SearchQueryId` (когда объём вырастет)
- [ ] Debezium CDC → Kafka вместо batch ETL (когда потребуется near-realtime)
- [ ] Дополнительные providers (superjob, hh api v2 employer-side, ...)
