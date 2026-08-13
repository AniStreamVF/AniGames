using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AniGames.WiiU;

public sealed class TitleKeyService
{
    private const string TitleKeysUrl = "http://vault.titlekeys.ovh/json";
    private const string NusCdnBase = "http://ccs.cdn.c.shop.nintendowifi.net/ccs/download";
    private readonly HttpClient _httpClient;
    private readonly ILogger<TitleKeyService> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private ReadOnlyCollection<WiiUTitleKey>? _cachedTitleKeys;
    private DateTime _lastRefresh = DateTime.MinValue;
    private readonly TimeSpan _cacheDuration = TimeSpan.FromHours(6);

    public TitleKeyService(HttpClient httpClient, ILogger<TitleKeyService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<WiiUTitleKey>> GetTitleKeysAsync(bool forceRefresh = false)
    {
        await _refreshLock.WaitAsync();
        try
        {
            if (!forceRefresh && _cachedTitleKeys != null && DateTime.UtcNow - _lastRefresh < _cacheDuration)
            {
                return _cachedTitleKeys;
            }

            _logger.LogInformation("Récupération des clés Wii U depuis {Url}", TitleKeysUrl);
            
            using var httpResp = await _httpClient.GetAsync(TitleKeysUrl);
            httpResp.EnsureSuccessStatusCode();
            var stream = await httpResp.Content.ReadAsStreamAsync();
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            var json = await reader.ReadToEndAsync();
            
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var rawData = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json, options);

            if (rawData == null)
                throw new InvalidOperationException("Impossible de parser la réponse de vault.titlekeys.ovh");

            var keys = rawData.Select(dict =>
            {
                var rawName = dict.GetValueOrDefault("name")
                              ?? dict.GetValueOrDefault("title")
                              ?? dict.GetValueOrDefault("titleName")
                              ?? dict.GetValueOrDefault("game_name");
                var cleanName = rawName?.Replace("\n", " ").Replace("\r", " ").Trim();

                var titleId = dict.GetValueOrDefault("titleID")
                              ?? dict.GetValueOrDefault("titleId")
                              ?? dict.GetValueOrDefault("title_id")
                              ?? string.Empty;

                var titleKey = dict.GetValueOrDefault("titleKey")
                               ?? dict.GetValueOrDefault("titleKey")
                               ?? dict.GetValueOrDefault("title_key")
                               ?? string.Empty;

                var region = dict.GetValueOrDefault("region")
                             ?? dict.GetValueOrDefault("regionID")
                             ?? dict.GetValueOrDefault("regionId")
                             ?? string.Empty;

                if (string.IsNullOrEmpty(titleId) || string.IsNullOrEmpty(titleKey))
                    return null;

                return new WiiUTitleKey
                {
                    TitleId = titleId,
                    TitleKey = titleKey,
                    Name = cleanName,
                    Region = region,
                    HasTicket = dict.GetValueOrDefault("ticket") == "1"
                };
            })
            .Where(k => k != null)
            .Select(k => k!)
            .ToList();

            _cachedTitleKeys = keys.AsReadOnly();
            _lastRefresh = DateTime.UtcNow;
            _logger.LogInformation("{Count} clés Wii U récupérées avec succès", keys.Count);
            
            return _cachedTitleKeys;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors de la récupération des clés Wii U");
            throw;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public WiiUTitleKey? GetTitleKeyById(string titleId)
    {
        return _cachedTitleKeys?.FirstOrDefault(k => k.TitleId.Equals(titleId, StringComparison.OrdinalIgnoreCase));
    }

    public string BuildTmdUrl(string titleId)
    {
        return $"{NusCdnBase}/{titleId}/tmd";
    }

    public string BuildContentUrl(string titleId, string contentId)
    {
        return $"{NusCdnBase}/{titleId}/{contentId}";
    }

    public string BuildTicketUrl(string titleId)
    {
        return $"{NusCdnBase}/{titleId}/cetk";
    }

    public string BuildH3Url(string titleId, string contentId)
    {
        return $"{NusCdnBase}/{titleId}/{contentId}.h3";
    }
}