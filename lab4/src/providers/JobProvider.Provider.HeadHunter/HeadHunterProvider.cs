using JobProvider.Domain.Entities;
using JobProvider.Domain.Entities.Config;
using JobProvider.Domain.Enums;
using JobProvider.Provider.Abstract;
using JobProvider.Provider.Abstract.Models;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Microsoft.Net.Http.Headers;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace JobProvider.Provider.HeadHunter;

/// <summary>
/// Реализация провайдера HeadHunter (hh.ru).
/// API: https://api.hh.ru
/// Авторизация: OAuth 2.0 client_credentials → POST /token.
/// Подход: SearchVacancies → список id, затем GetVacancy → детали каждой.
/// </summary>
public class HeadHunterProvider : IJobProviderStrategy
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<HeadHunterProvider> _logger;
    private readonly Uri _tokenEndpoint;

    private string? _accessToken;
    private string? _tokenType;
    private string? _userAgent;

    public HeadHunterProvider(
        HttpClient httpClient,
        ILogger<HeadHunterProvider> logger,
        IOptions<ProvidersOptions> providersOptions)
    {
        _httpClient = httpClient;
        _logger = logger;

        var providerConfig = providersOptions.Value.Providers
            .GetValueOrDefault(ProviderType.HeadHunter)
            ?? throw new InvalidOperationException(
                "Не настроен ProviderOptions:Providers:HeadHunter.");

        var integration = providerConfig.Integrations
            .Where(x => x.Enabled && string.Equals(x.Kind, "native", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Priority)
            .FirstOrDefault()
            ?? throw new InvalidOperationException(
                "Для HeadHunter не настроена включённая native-интеграция.");

        var settingsJson = System.Text.Json.JsonSerializer.Serialize(integration.Settings);
        var config = System.Text.Json.JsonSerializer.Deserialize<NativeHHConfig>(settingsJson)
            ?? throw new InvalidOperationException(
                $"Не удалось прочитать настройки интеграции HeadHunter '{integration.Name}'.");

        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException(
                $"Для HeadHunter '{integration.Name}' задан некорректный BaseUrl: '{config.BaseUrl}'.");
        }

        _httpClient.BaseAddress = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
        _tokenEndpoint = new Uri(_httpClient.BaseAddress, "token");
    }

    public ProviderType ProviderType => ProviderType.HeadHunter;

    /// <summary>
    /// Авторизация через OAuth 2.0 client_credentials.
    /// Выполняет POST /token для получения access_token.
    /// Требуются: ClientId, ClientSecret, UserAgent.
    /// Если передан Token — используется как готовый access_token (Bearer).
    /// </summary>
    public async Task<AuthResult> AuthenticateAsync(ProviderCredentials credentials, CancellationToken ct = default)
    {
        var result = new AuthResult();
        _userAgent = credentials.UserAgent ?? "JobProvider/1.0 (contact@example.com)";

        // Если есть ClientId + ClientSecret — выполняем OAuth client_credentials flow
        if (!string.IsNullOrEmpty(credentials.ClientId) && !string.IsNullOrEmpty(credentials.ClientSecret))
        {
            _logger.LogInformation("HH: Выполняю OAuth client_credentials авторизацию...");

            var tokenRequest = new HttpRequestMessage(HttpMethod.Post, _tokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = credentials.ClientId,
                    ["client_secret"] = credentials.ClientSecret,
                    ["grant_type"] = "client_credentials"
                })
            };
            tokenRequest.Headers.TryAddWithoutValidation("User-Agent", _userAgent);

            var response = await _httpClient.SendAsync(tokenRequest, ct);
            var responseBody = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("HH OAuth ошибка {StatusCode}: {Body}", response.StatusCode, responseBody);
                throw new InvalidOperationException(
                    $"HH OAuth авторизация не удалась: {response.StatusCode}. Ответ: {responseBody}");
            }

            var tokenData = JsonConvert.DeserializeObject<HhTokenResponse>(responseBody, JsonSettings);
            
            if (tokenData is null || string.IsNullOrEmpty(tokenData.AccessToken))
            {
                _logger.LogError("HH OAuth: не удалось распарсить ответ токена: {Body}", responseBody);
                throw new InvalidOperationException("HH OAuth: пустой access_token в ответе");
            }

            // Get Cookies
            if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
            {
                var parts = SetCookieHeaderValue.Parse(cookies.First());
                result.ExpiresAt = parts.Expires;
            }
            
            _accessToken = result.SessionToken = tokenData.AccessToken;
            // HH API возвращает token_type в нижнем регистре ("bearer") - капитализируем
            _tokenType = result.SessionTokenType = char.ToUpper(tokenData.TokenType[0]) + tokenData.TokenType[1..];

            _logger.LogInformation("HH: OAuth авторизация успешна. TokenType: {TokenType}, ExpiresIn: {Expires}с",
                _tokenType, result.ExpiresAt);
        }
        // Fallback: если передан готовый Token — используем как Bearer
        else if (!string.IsNullOrEmpty(credentials.Token))
        {
            _logger.LogInformation("HH: Используется готовый токен (Bearer)");
            _accessToken = credentials.Token;
            _tokenType = "Bearer";
        }
        else
        {
            _logger.LogWarning("HH: Нет учётных данных для авторизации. Запросы будут без токена.");
            return new AuthResult { Error = true };
        }

        // Настроить default headers
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"{_tokenType} {_accessToken}");
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("HH-User-Agent", _userAgent);
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", _userAgent);
        result.Error = false;
        return result;
    }

    public async Task SetSessionAsync(ProviderSession sessCredentials, CancellationToken ct = default)
    {
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("HH-User-Agent", _userAgent);
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", _userAgent);
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"{sessCredentials.SessionType} {sessCredentials.SessionToken}");
    }

    public async Task<VacancySearchResult> SearchVacanciesAsync(
        string query, string? region = null, int page = 0, int perPage = 100,
        Dictionary<string, string>? additionalParams = null, CancellationToken ct = default)
    {
        // hh.ru API: GET /vacancies?text=...&area=...&page=...&per_page=...
        var queryParams = new List<string>
        {
            $"text={Uri.EscapeDataString(query)}",
            $"page={page}",
            $"per_page={Math.Min(perPage, 100)}" // hh.ru max 100
        };
        var meta = new JObject();

        // Регион: area_id для hh.ru (1 = Москва, 2 = СПб, 113 = Россия)
        if (!string.IsNullOrEmpty(region))
            queryParams.Add($"area={Uri.EscapeDataString(region)}");

        if (additionalParams is not null)
        {
            foreach (var (key, value) in additionalParams)
                queryParams.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
        }

        var url = $"/vacancies?{string.Join("&", queryParams)}";
        _logger.LogDebug("HH Search: {Url}", url);

        var response = await _httpClient.GetAsync(url, ct);
        var rawJson = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError(
                "HH API error. StatusCode: {StatusCode}, Url: {Url}, Body: {Body}",
                response.StatusCode,
                url,
                rawJson);

            throw new HttpRequestException(
                $"HH API error: {(int)response.StatusCode} {response.ReasonPhrase}. Body: {rawJson}");
        }

        var hhResult = JsonConvert.DeserializeObject<HhSearchResponse>(rawJson, JsonSettings);
        
        if (hhResult is null)
            return new VacancySearchResult();
        
        meta["NewestJob"] = hhResult.Items?[0].PublishedAt;
        meta["OldestJob"] = hhResult.Items?[^1].PublishedAt;
        return new VacancySearchResult
        {
            VacancyIds = hhResult.Items?.Select(i => i.Id).ToList() ?? [],
            TotalCount = hhResult.Found,
            Page = hhResult.Page,
            TotalPages = hhResult.Pages,
            MetaData = meta
        };
    }

    public async Task<List<string>> FetchAllVacancyIdsAsync(CollectionRun run, string query, string? region = null, CancellationToken ct = default)
    {
        var allIds = new HashSet<string>();
        var perPage = 100;
        var dateTo = DateTimeOffset.UtcNow;
        
        
        while (!ct.IsCancellationRequested)
        {
            var searchParams = new Dictionary<string, string>
            {
                ["order_by"] = "publication_time",
                ["date_from"] = "2000-01-01",
                ["date_to"] = dateTo.ToString("yyyy-MM-ddTHH:mm:sszzz")
            };
            DateTimeOffset? windowOldestDate = null;
            var page = 0;
            while (!ct.IsCancellationRequested)
            {
                var result = await SearchVacanciesAsync(query, region, page, perPage, searchParams, ct: ct);
                if (result.VacancyIds.Count == 0)
                    break;
                foreach (var id in result.VacancyIds)
                    allIds.Add(id);
                
                run.TotalFound = Math.Max(run.TotalFound, result.TotalCount);
                
                if (result.MetaData["OldestJob"] is not null)
                    windowOldestDate = (DateTime)result.MetaData["OldestJob"]!;
                
                _logger.LogDebug("Окно до {DateTo}, страница {Page}/{TotalPages}: получено {CountPage} ID (всего собрано: {CountAll}/{Total})", 
                    dateTo, page, result.TotalPages, result.VacancyIds.Count, allIds.Count, run.TotalFound);
                page++;
                if(page >= result.TotalPages)
                    break;
                
                await Task.Delay(300, ct);
            }
            if (windowOldestDate is null || windowOldestDate >= dateTo)
                break;
            dateTo = windowOldestDate.Value;
            await Task.Delay(300, ct);
        }
        _logger.LogInformation(
            "Всего собрано {Count} уникальных ID вакансий (TotalFound: {Total})", allIds.Count, run.TotalFound);
        return allIds.ToList();
    }
    
    /*
     private async Task<List<string>> FetchAllVacancyIdsAsync(
           IJobProviderStrategy provider, SearchQuery query, CollectionRun run, CancellationToken ct)
       {
           var allIds = new List<string>();
           var page = 0;

           while (!ct.IsCancellationRequested)
           {
               var result = await provider.SearchVacanciesAsync(
                   query.Text, query.Region, page, 100, ct: ct);

               allIds.AddRange(result.VacancyIds);
               run.TotalFound = result.TotalCount;

               logger.LogDebug("Страница {Page}/{TotalPages}: получено {Count} ID", page, result.TotalPages, result.VacancyIds.Count);

               page++;
               if (page >= result.TotalPages || result.VacancyIds.Count == 0)
                   break;

               // Небольшая пауза между страницами поиска
               await Task.Delay(200, ct);
           }

           logger.LogInformation("Всего получено {Count} ID вакансий (total на провайдере: {Total})",
               allIds.Count, run.TotalFound);

           return allIds.Distinct().ToList();
       }
     */

    public async Task<VacancyData?> GetVacancyAsync(string externalId, CancellationToken ct = default)
    {
        var url = $"/vacancies/{externalId}";
        _logger.LogDebug("HH GetVacancy: {Url}", url);

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("HH GetVacancy {ExternalId} вернул {StatusCode}", externalId, response.StatusCode);
            return null;
        }

        var rawJson = await response.Content.ReadAsStringAsync(ct);
        var hhVacancy = JsonConvert.DeserializeObject<HhVacancyResponse>(rawJson, JsonSettings);
        if (hhVacancy is null) return null;

        return new VacancyData
        {
            ExternalId = hhVacancy.Id,
            Title = hhVacancy.Name ?? "Без названия",
            CompanyName = hhVacancy.Employer?.Name,
            Location = hhVacancy.Area?.Name,
            SalaryFrom = hhVacancy.Salary?.From,
            SalaryTo = hhVacancy.Salary?.To,
            SalaryCurrency = hhVacancy.Salary?.Currency,
            Url = hhVacancy.AlternateUrl ?? hhVacancy.Url,
            Description = hhVacancy.Description,
            Experience = hhVacancy.Experience?.Name,
            Employment = hhVacancy.Employment?.Name,
            Schedule = hhVacancy.Schedule?.Name,
            PublishedAt = hhVacancy.PublishedAt?.ToUniversalTime(),
            RawJson = rawJson
        };
    }

    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        ContractResolver = new DefaultContractResolver
        {
            NamingStrategy = new SnakeCaseNamingStrategy()
        },
        NullValueHandling = NullValueHandling.Ignore
    };

    #region HH API Response Models

    private class HhTokenResponse
    {
        public string AccessToken { get; set; } = "";
        public string TokenType { get; set; } = "bearer";
    }

    private class HhSearchResponse
    {
        public List<HhSearchItem>? Items { get; set; }
        public int Found { get; set; }
        public int Page { get; set; }
        public int Pages { get; set; }
        public int PerPage { get; set; }
    }

    private class HhSearchItem
    {
        [JsonProperty("id")]
        public required string Id { get; set; }
        [JsonProperty("published_at")]
        public required DateTime PublishedAt { get; set; }
        [JsonProperty("created_at")]
        public required DateTime CreatedAt { get; set; }
        
    }

    private class HhVacancyResponse
    {
        [JsonProperty("id")]
        public required string Id { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Url { get; set; }
        public string? AlternateUrl { get; set; }
        public DateTimeOffset? PublishedAt { get; set; }
        public HhSalary? Salary { get; set; }
        public HhArea? Area { get; set; }
        public HhEmployer? Employer { get; set; }
        public HhNamedEntity? Experience { get; set; }
        public HhNamedEntity? Employment { get; set; }
        public HhNamedEntity? Schedule { get; set; }
    }

    private class HhSalary
    {
        public decimal? From { get; set; }
        public decimal? To { get; set; }
        public string? Currency { get; set; }
        public bool? Gross { get; set; }
    }

    private class HhArea
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    private class HhEmployer
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    private class HhNamedEntity
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    #endregion
}