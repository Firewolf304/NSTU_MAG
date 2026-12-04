using System.Net;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Provider.Abstract;
using JobProvider.Provider.Abstract.Models;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Microsoft.Net.Http.Headers;

namespace JobProvider.Provider.HabrCareer;

/// <summary>
/// Реализация провайдера Habr Карьера.
/// API: https://career.habr.com/api
/// Авторизация: OAuth 2.0 client_credentials -> POST /token.
/// </summary>

public class HabrCareerProvider (
    HttpClient httpClient, 
    ILogger<HabrCareerProvider> logger) : IJobProviderStrategy
{
    public ProviderType ProviderType { get; } = ProviderType.Habr;
    private readonly HttpClient _httpClient = httpClient;
    private readonly ILogger<HabrCareerProvider> _logger = logger;
    
    private string? _accessToken = "{HONEY}";
    private string? _tokenType;
    private string? _userAgent;
    
    private const string BaseUrl = "https://career.habr.com";
    private const string BaseUrlAuth = $"{BaseUrl}/integrations/oauth/token";
    private const string BaseUrlFrontend = $"{BaseUrl}/api/frontend";
    
    /// <summary>
    /// Авторизация через OAuth 2.0 client_credentials.
    /// </summary>
    public Task<AuthResult> AuthenticateAsync(ProviderCredentials credentials, CancellationToken ct = default)
    {
        var result = new AuthResult();
        _userAgent = credentials.UserAgent ?? "JobProvider/1.0 (contact@example.com)";

        if (!string.IsNullOrEmpty(credentials.ClientId) && !string.IsNullOrEmpty(credentials.ClientSecret))
        {
            _logger.LogInformation("Habr: Выполняю OAuth client_credentials авторизацию...");
            var requestAccess = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrlAuth}")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = credentials.ClientId,
                    ["client_secret"] = credentials.ClientSecret,
                    ["redirect_uri"] = credentials.RedirectURI,
                })
            };
            requestAccess.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
            var response = _httpClient.SendAsync(requestAccess, ct);
            if (response.Result.StatusCode == HttpStatusCode.Found)
            {
                
            }
            
        }


        throw new NotImplementedException();
    }

    public Task SetSessionAsync(ProviderSession sessCredentials, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }

    public Task<VacancySearchResult> SearchVacanciesAsync(string query, string? region = null, int page = 0, int perPage = 100,
        Dictionary<string, string>? additionalParams = null, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }

    public Task<List<string>> FetchAllVacancyIdsAsync(CollectionRun run, string query, string? region = null, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }

    public Task<VacancyData?> GetVacancyAsync(string externalId, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }

    #region ApiHabr
    
    private enum OProviderType
    {
        Native = 0,
        Apify = 1,
    }
    

    #endregion
    
    
}