using Newtonsoft.Json.Linq;

namespace JobProvider.Provider.Abstract.Models;

/// <summary>
/// Результат поиска вакансий — список ID + метаданные.
/// </summary>
public class VacancySearchResult
{
    /// <summary>
    /// Список внешних ID вакансий.
    /// </summary>
    public List<string> VacancyIds { get; set; } = [];

    /// <summary>
    /// Общее число вакансий по запросу (total на провайдере).
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// Текущая страница.
    /// </summary>
    public int Page { get; set; }

    /// <summary>
    /// Всего страниц.
    /// </summary>
    public int TotalPages { get; set; }
    
    /// <summary>
    /// Метаданные
    /// </summary>
    public JObject MetaData {get; set;}
}
