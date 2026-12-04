namespace JobProvider.Qualifier.Services;

/// <summary>
/// Настройки квалификатора (секция "Qualifier" в appsettings).
/// </summary>
public class QualifierOptions
{
    public const string SectionName = "Qualifier";

    /// <summary>Интервал между циклами квалификации.</summary>
    public TimeSpan CycleInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Вакансия считается удалённой на провайдере, если её не видели дольше этого срока
    /// И при этом ядро за это время реально ходило к провайдеру (см. <see cref="MaxCollectionRunAge"/>).
    /// </summary>
    public TimeSpan DeletedAfter { get; set; } = TimeSpan.FromDays(3);

    /// <summary>
    /// Максимальный возраст последнего УСПЕШНОГО сбора, при котором мы доверяем «свежести» данных.
    /// Если ядро молчит дольше — детект удалённых и правило Stale отключаются:
    /// молчание коллектора не означает, что вакансий нет на провайдере.
    /// </summary>
    public TimeSpan MaxCollectionRunAge { get; set; } = TimeSpan.FromHours(6);

    /// <summary>Вакансия считается «мёртвой» (Stale), если её не видели дольше этого срока.</summary>
    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Минимальный размер выборки зарплат для расчёта среза.</summary>
    public int MinSalarySample { get; set; } = 10;

    /// <summary>Сколько вакансий отдавать в топе.</summary>
    public int TopCount { get; set; } = 3;
    

    /// <summary>Порог количества вакансий с одинаковым ContentHash для признака DuplicateContent.</summary>
    public int DuplicateContentThreshold { get; set; } = 3;

    /// <summary>
    /// Признаки спамного/мусорного описания. Правило срабатывает, только если в описании
    /// встречаются как минимум две разные фразы из списка; заголовок не проверяется.
    /// </summary>
    public string[] StopPhrases { get; set; } = [];

    /// <summary>
    /// Глобальный чёрный список фраз. Совпадение в заголовке или описании сразу
    /// исключает вакансию независимо от поискового запроса.
    /// </summary>
    public string[] GlobalBlacklistPhrases { get; set; } = [];

}
