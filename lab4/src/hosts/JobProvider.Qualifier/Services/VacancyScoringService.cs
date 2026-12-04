using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using System.Text;

namespace JobProvider.Qualifier.Services;

/// <summary>
/// Контекст квалификации одного поискового запроса.
/// Главное здесь — «время коллектора», а не настенные часы:
/// если ядро давно не собирало, мы НЕ имеем права судить об удалении вакансий на провайдере.
/// </summary>
/// <param name="LastSweepAt">Старт последнего успешного (полного/частичного) сбора по запросу. null — сборов не было.</param>
/// <param name="Stats">Зарплатный срез запроса (может быть null, если выборка мала).</param>
public record QualificationContext(DateTimeOffset? LastSweepAt, QuerySalaryStats? Stats)
{
    /// <summary>Можно ли делать выводы о «пропаже» вакансии на провайдере.</summary>
    public bool CanJudgeFreshness => LastSweepAt.HasValue;
}

/// <summary>
/// Линейный скоринг вакансий: качество контента, доверие, правила блэклиста.
/// Никакого ML — только детерминированные правила с весами.
/// Маска причин считается ПОЛНОСТЬЮ заново на каждом цикле (не накапливается),
/// поэтому ошибочные вердикты самоисправляются.
/// </summary>
public class VacancyScoringService(QualifierOptions options)
{
    /// <summary>
    /// Причины, при которых вакансия реально скрывается из выдачи (IsBlacklist = true).
    /// Остальные — «мягкие»: фиксируются в маске, влияют на скоринг, но не выкидывают вакансию.
    /// </summary>
    public const BlacklistReason HardReasons =
        BlacklistReason.ProviderDeleted
        | BlacklistReason.SpamContent
        | BlacklistReason.StopPhrases
        | BlacklistReason.MeaninglessTitle
        | BlacklistReason.DuplicateContent
        | BlacklistReason.UntrustedEmployer
        | BlacklistReason.AnomalousSalaryHigh
        | BlacklistReason.Stale
        | BlacklistReason.QueryMismatch;

    /// <summary>Является ли набор причин основанием скрыть вакансию.</summary>
    public static bool IsHardBlacklisted(BlacklistReason reasons) => (reasons & HardReasons) != 0;

    /// <summary>
    /// Качество контента вакансии: насколько полно заполнены поля. Диапазон [0, 1].
    /// </summary>
    public decimal ComputeQualityScore(Vacancy vacancy)
    {
        decimal score = 0m;

        if (!string.IsNullOrWhiteSpace(vacancy.Description) && vacancy.Description.Length > 500)
            score += 0.30m;
        else if (!string.IsNullOrWhiteSpace(vacancy.Description) && vacancy.Description.Length > 200)
            score += 0.15m;

        if (vacancy.SalaryFrom.HasValue || vacancy.SalaryTo.HasValue)
            score += 0.20m;

        if (!string.IsNullOrWhiteSpace(vacancy.Experience)) score += 0.07m;
        if (!string.IsNullOrWhiteSpace(vacancy.Employment)) score += 0.07m;
        if (!string.IsNullOrWhiteSpace(vacancy.Schedule)) score += 0.06m;

        if (!string.IsNullOrWhiteSpace(vacancy.CompanyName)) score += 0.15m;
        if (!string.IsNullOrWhiteSpace(vacancy.Location)) score += 0.15m;

        return Math.Clamp(score, 0m, 1m);
    }

    /// <summary>
    /// Доверие к вакансии: штрафы за признаки мусора. Диапазон [0, 1].
    /// </summary>
    public decimal ComputeTrustScore(Vacancy vacancy, QuerySalaryStats? stats)
    {
        decimal trust = 1.0m;

        if (string.IsNullOrWhiteSpace(vacancy.Url))
            trust -= 0.20m;

        if (!vacancy.SalaryFrom.HasValue && !vacancy.SalaryTo.HasValue && MostHaveSalary(stats))
            trust -= 0.20m;

        if (string.IsNullOrWhiteSpace(vacancy.Description) || vacancy.Description.Length < 200)
            trust -= 0.15m;

        if (string.IsNullOrWhiteSpace(vacancy.CompanyName))
            trust -= 0.15m;

        if (vacancy.LastChangedAt.HasValue &&
            vacancy.LastChangedAt.Value - vacancy.FirstSeenAt < TimeSpan.FromDays(1) &&
            vacancy.LastSeenAt - vacancy.FirstSeenAt > TimeSpan.FromDays(7))
        {
            // Быстро менялась в первые сутки — возможно, «живой» репост
            trust -= 0.10m;
        }

        return Math.Clamp(trust, 0m, 1m);
    }

    /// <summary>
    /// Применение правил блэклиста. Возвращает полную битовую маску причин (без учёта предыдущего состояния).
    /// </summary>
    public BlacklistReason ApplyBlacklistRules(
        Vacancy vacancy,
        QualificationContext context,
        int duplicateContentCount,
        IReadOnlyCollection<string>? queryBlacklistPhrases = null,
        string? queryText = null)
    {
        var reasons = BlacklistReason.None;
        var stats = context.Stats;

        // ── Контент ────────────────────────────────────────────
        if (string.IsNullOrWhiteSpace(vacancy.Description) || vacancy.Description.Length < 100)
            reasons |= BlacklistReason.ShortDescription;

        if (!string.IsNullOrWhiteSpace(vacancy.Description))
        {
            var description = vacancy.Description;
            var hits = options.StopPhrases.Count(p => description.Contains(p, StringComparison.OrdinalIgnoreCase));
            if (hits >= 2) reasons |= BlacklistReason.StopPhrases;
        }

        // Глобальные фразы защищают от фейковых вакансий, локальные — от нерелевантных
        // конкретному запросу. Для обоих списков достаточно одного совпадения.
        var blacklistPhrases = (options.GlobalBlacklistPhrases ?? [])
            .Concat(queryBlacklistPhrases ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p));
        if (blacklistPhrases.Any(p => ContainsPhrase(vacancy, p)))
            reasons |= BlacklistReason.StopPhrases;

        if (string.IsNullOrWhiteSpace(vacancy.Title) || vacancy.Title.Trim().Length < 3)
            reasons |= BlacklistReason.MeaninglessTitle;

        // Внешний поиск может возвращать «похожие» либо вообще нерелевантные вакансии.
        // В выдаче оставляем только вакансии, в title которых есть все значимые слова запроса.
        if (!string.IsNullOrWhiteSpace(queryText) && !TitleMatchesQuery(vacancy.Title, queryText))
            reasons |= BlacklistReason.QueryMismatch;

        // ── Зарплата ───────────────────────────────────────────
        var normalized = NormalizeSalary(vacancy);
        if (normalized > 0 && stats is not null && stats.SampleSize >= options.MinSalarySample)
        {
            if (stats.P95 > 0 && normalized > stats.P95 * 1.5m) reasons |= BlacklistReason.AnomalousSalaryHigh;
            if (stats.P5 > 0 && normalized < stats.P5 * 0.5m) reasons |= BlacklistReason.AnomalousSalaryLow;
        }

        if (!vacancy.SalaryFrom.HasValue && !vacancy.SalaryTo.HasValue && MostHaveSalary(stats))
            reasons |= BlacklistReason.SuspiciousNoSalary;

        // ── Работодатель ───────────────────────────────────────
        if (string.IsNullOrWhiteSpace(vacancy.CompanyName))
            reasons |= BlacklistReason.EmptyCompany;

        // ── Дубликаты ──────────────────────────────────────────
        if (duplicateContentCount > options.DuplicateContentThreshold)
            reasons |= BlacklistReason.DuplicateContent;

        // ── Метаданные ─────────────────────────────────────────
        if (string.IsNullOrWhiteSpace(vacancy.Url))
            reasons |= BlacklistReason.NoUrl;

        // Stale считается от времени последнего сбора, а не от настенных часов:
        // если коллектор стоит неделю, это проблема коллектора, а не вакансий.
        if (context.LastSweepAt is { } sweepAt && sweepAt - vacancy.LastSeenAt > options.StaleAfter)
            reasons |= BlacklistReason.Stale;

        return reasons;
    }

    private static bool ContainsPhrase(Vacancy vacancy, string phrase)
        => vacancy.Title.Contains(phrase, StringComparison.OrdinalIgnoreCase)
           || (!string.IsNullOrWhiteSpace(vacancy.Description)
               && vacancy.Description.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    private static bool TitleMatchesQuery(string title, string query)
    {
        var queryTokens = Tokenize(query).Distinct(StringComparer.Ordinal).ToArray();
        if (queryTokens.Length == 0)
            return true;

        var titleTokens = Tokenize(title).ToHashSet(StringComparer.Ordinal);
        return queryTokens.All(titleTokens.Contains);
    }

    private static IEnumerable<string> Tokenize(string value)
    {
        var token = new StringBuilder();
        foreach (var character in value.ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                token.Append(character switch
                {
                    // HH и пользователи смешивают латиницу и кириллицу в «1C»/«1С».
                    'C' => 'С',
                    _ => character
                });
                continue;
            }

            if (token.Length > 0)
            {
                yield return token.ToString();
                token.Clear();
            }
        }

        if (token.Length > 0)
            yield return token.ToString();
    }

    /// <summary>
    /// Пропала ли вакансия из выдачи провайдера.
    /// Решение принимается ТОЛЬКО по факту прошедших сборов: вакансию должны были не увидеть
    /// в сборах, покрывающих окно <see cref="QualifierOptions.DeletedAfter"/>.
    /// </summary>
    public bool IsMissingOnProvider(Vacancy vacancy, QualificationContext context)
        => context.LastSweepAt is { } sweepAt && vacancy.LastSeenAt < sweepAt - options.DeletedAfter;

    /// <summary>
    /// Нормализация зарплаты: медиана (от, до). Если только одна граница — берём её.
    /// </summary>
    public static decimal NormalizeSalary(Vacancy vacancy)
    {
        if (vacancy.SalaryFrom.HasValue && vacancy.SalaryTo.HasValue)
            return (vacancy.SalaryFrom.Value + vacancy.SalaryTo.Value) / 2m;

        return vacancy.SalaryFrom ?? vacancy.SalaryTo ?? 0m;
    }

    /// <summary>Указана ли зарплата у подавляющего большинства вакансий среза (>80%).</summary>
    private bool MostHaveSalary(QuerySalaryStats? stats)
        => stats is not null
           && stats.SampleSize >= options.MinSalarySample
           && (decimal)stats.SampleSize / Math.Max(stats.TotalCount, 1) > 0.8m;
}
