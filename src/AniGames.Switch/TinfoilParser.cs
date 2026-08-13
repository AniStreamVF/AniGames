using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace AniGames.Switch;

public sealed class TinfoilParser
{
    // Liste des sources officielles Tinfoil à intégrer
    private readonly Dictionary<string, string> _predefinedSources = new()
    {
        ["Ghost eShop"] = "https://ghostland.at",
        ["Gandalf eShop"] = "https://gandalfsax.com",
        ["PixelGoblin"] = "https://pixelgoblin.link"
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<TinfoilParser> _logger;

    public TinfoilParser(HttpClient httpClient, ILogger<TinfoilParser> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        // Ajout des headers pour simuler un client Tinfoil standard
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Tinfoil/4.0");
    }

    public IReadOnlyDictionary<string, string> GetPredefinedSources() => _predefinedSources.AsReadOnly();

    public async Task<List<TinfoilLocation>> FetchUniversalIndexAsync(string universalIndexUrl)
    {
        try
        {
            _logger.LogInformation("Récupération de l'index universel Tinfoil : {Url}", universalIndexUrl);
            var index = await _httpClient.GetFromJsonAsync<TinfoilIndex>(universalIndexUrl);
            
            if (index?.Locations == null)
            {
                _logger.LogWarning("Aucune location trouvée dans l'index universel");
                return new List<TinfoilLocation>();
            }

            _logger.LogInformation("{Count} emplacements récupérés depuis l'index", index.Locations.Count);
            return index.Locations;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors de la récupération de l'index universel");
            throw;
        }
    }

    public async Task<List<TinfoilFile>> FetchShopCatalogAsync(string shopUrl, string? username = null, string? password = null)
    {
        try
        {
            if (!string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password))
            {
                var credentials = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{username}:{password}"));
                _httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
            }

            _logger.LogInformation("Récupération du catalogue du shop : {Url}", shopUrl);
            var catalog = await _httpClient.GetFromJsonAsync<TinfoilShopCatalog>(shopUrl);

            if (catalog?.Files == null)
            {
                _logger.LogWarning("Aucun fichier trouvé dans le catalogue {ShopUrl}", shopUrl);
                return new List<TinfoilFile>();
            }

            _logger.LogInformation("{Count} fichiers trouvés dans le catalogue", catalog.Files.Count);
            return catalog.Files;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors de la récupération du catalogue {ShopUrl}", shopUrl);
            throw;
        }
    }
}