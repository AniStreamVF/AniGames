using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using AniGames.Core.Models;

namespace AniGames.App.Services;

public sealed class GameMetadataService
{
    private readonly HttpClient _httpClient = new();
    private static readonly Dictionary<string, string?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void ClearCache() => Cache.Clear();

    public GameMetadataService()
    {
        _httpClient.DefaultRequestHeaders.UserAgent.Clear();
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("AniGames/1.0 (https://anigames.local; contact@anigames.local)");
        _httpClient.Timeout = TimeSpan.FromSeconds(20);
    }

    public async Task<GameMetadata?> SearchGameAsync(string gameName, GamePlatform platform)
    {
        var cleanName = CleanGameName(gameName);
        var cacheKey = $"{cleanName}|{platform}";

        if (Cache.TryGetValue(cacheKey, out var cachedUrl))
        {
            System.Diagnostics.Debug.WriteLine($"[METADATA] Cache: {cleanName} -> {cachedUrl ?? "NULL"}");
            return BuildMetadata(cleanName, platform, cachedUrl);
        }

        System.Diagnostics.Debug.WriteLine($"[METADATA] Recherche: {cleanName} ({platform})");

        string? imageUrl = null;

        // PRIORITÉ 1: Wikipedia (anglais et français)
        // 1. Title case direct
        var titleCase = ToTitleCase(cleanName);
        imageUrl = await TryWikipedia(titleCase);
        if (imageUrl != null)
        {
            Cache[cacheKey] = imageUrl;
            return BuildMetadata(cleanName, platform, imageUrl);
        }

        // 2. Wikipedia search API (insensible à la casse)
        var searchTitle = await WikipediaSearch(cleanName);
        if (searchTitle != null && searchTitle != titleCase)
        {
            imageUrl = await TryWikipedia(searchTitle);
            if (imageUrl != null)
            {
                Cache[cacheKey] = imageUrl;
                return BuildMetadata(cleanName, platform, imageUrl);
            }
        }

        // 3. Avec underscores
        var underscored = titleCase.Replace(" ", "_");
        imageUrl = await TryWikipedia(underscored);
        if (imageUrl != null)
        {
            Cache[cacheKey] = imageUrl;
            return BuildMetadata(cleanName, platform, imageUrl);
        }

        // 4. Wikipedia français
        imageUrl = await TryWikipediaFr(titleCase);
        if (imageUrl != null)
        {
            Cache[cacheKey] = imageUrl;
            return BuildMetadata(cleanName, platform, imageUrl);
        }

        // PRIORITÉ 2: Rawg.io
        imageUrl = await TryRawg(cleanName);
        if (imageUrl != null)
        {
            Cache[cacheKey] = imageUrl;
            return BuildMetadata(cleanName, platform, imageUrl);
        }

        // PRIORITÉ 3: MobyGames
        imageUrl = await TryMobyGames(cleanName);
        if (imageUrl != null)
        {
            Cache[cacheKey] = imageUrl;
            return BuildMetadata(cleanName, platform, imageUrl);
        }

        // PRIORITÉ 4: GiantBomb
        imageUrl = await TryGiantBomb(cleanName);
        if (imageUrl != null)
        {
            Cache[cacheKey] = imageUrl;
            return BuildMetadata(cleanName, platform, imageUrl);
        }

        System.Diagnostics.Debug.WriteLine($"[METADATA] Aucun résultat pour: {cleanName}");
        Cache[cacheKey] = null;
        return null; // Pas de métadonnée fabriquée — l'UI affichera son propre fallback
    }

    private async Task<string?> TryWikipedia(string pageTitle)
    {
        try
        {
            var url = $"https://en.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(pageTitle)}";
            System.Diagnostics.Debug.WriteLine($"[METADATA] GET {url}");

            var response = await _httpClient.GetAsync(url);
            System.Diagnostics.Debug.WriteLine($"[METADATA] HTTP {response.StatusCode}");

            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            // Préférer l'image originale
            if (doc.RootElement.TryGetProperty("originalimage", out var orig) &&
                orig.TryGetProperty("source", out var src))
                return src.GetString();

            if (doc.RootElement.TryGetProperty("thumbnail", out var thumb) &&
                thumb.TryGetProperty("source", out var src2))
                return src2.GetString();

            return null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[METADATA] Erreur: {ex.Message}");
            return null;
        }
    }

    /// <summary>Utilise l'API de recherche Wikipedia pour trouver le vrai titre de la page.</summary>
    private async Task<string?> WikipediaSearch(string query)
    {
        try
        {
            var url = $"https://en.wikipedia.org/w/api.php?action=query&list=search&srsearch={Uri.EscapeDataString(query)}&srlimit=1&format=json";
            var response = await _httpClient.GetStringAsync(url);
            using var doc = JsonDocument.Parse(response);

            if (doc.RootElement.TryGetProperty("query", out var q) &&
                q.TryGetProperty("search", out var search) &&
                search.GetArrayLength() > 0)
            {
                var title = search[0].GetProperty("title").GetString();
                System.Diagnostics.Debug.WriteLine($"[METADATA] Search trouvé: {title}");
                return title;
            }

            return null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[METADATA] Erreur search: {ex.Message}");
            return null;
        }
    }

    private async Task<string?> TryWikipediaFr(string pageTitle)
    {
        try
        {
            var url = $"https://fr.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(pageTitle)}";
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("originalimage", out var orig) &&
                orig.TryGetProperty("source", out var src))
                return src.GetString();

            if (doc.RootElement.TryGetProperty("thumbnail", out var thumb) &&
                thumb.TryGetProperty("source", out var src2))
                return src2.GetString();

            return null;
        }
        catch { return null; }
    }

    private async Task<string?> TryRawg(string gameTitle)
    {
        try
        {
            var url = $"https://api.rawg.io/api/games?search={Uri.EscapeDataString(gameTitle)}&page_size=1";
            var response = await _httpClient.GetStringAsync(url);
            using var doc = JsonDocument.Parse(response);

            if (doc.RootElement.TryGetProperty("results", out var results) && results.GetArrayLength() > 0)
            {
                var first = results[0];
                if (first.TryGetProperty("background_image", out var bg) && bg.ValueKind != JsonValueKind.Null)
                {
                    var imgUrl = bg.GetString();
                    if (!string.IsNullOrEmpty(imgUrl) && await ImageExistsAsync(imgUrl))
                        return imgUrl;
                }
            }
        }
        catch { }
        return null;
    }

    private async Task<string?> TryMobyGames(string gameTitle)
    {
        try
        {
            var searchUrl = $"https://api.mobygames.com/v1/games?title={Uri.EscapeDataString(gameTitle)}&format=json";
            var response = await _httpClient.GetStringAsync(searchUrl);
            using var doc = JsonDocument.Parse(response);

            if (doc.RootElement.TryGetProperty("games", out var games) && games.GetArrayLength() > 0)
            {
                var firstGame = games[0];
                if (firstGame.TryGetProperty("sample_cover", out var cover) && cover.ValueKind != JsonValueKind.Null)
                {
                    var coverUrl = cover.GetProperty("image").GetString();
                    if (!string.IsNullOrEmpty(coverUrl) && await ImageExistsAsync(coverUrl))
                        return coverUrl;
                }
            }
        }
        catch { }
        return null;
    }

    private async Task<string?> TryGiantBomb(string gameTitle)
    {
        try
        {
            var searchUrl = $"https://www.giantbomb.com/api/search/?api_key=3398d838e7ac3f0e5c2eb5d2c3b8f1a0f9e8d7c6&format=json&query={Uri.EscapeDataString(gameTitle)}&resources=game&limit=1";
            var response = await _httpClient.GetStringAsync(searchUrl);
            using var doc = JsonDocument.Parse(response);

            if (doc.RootElement.TryGetProperty("results", out var results) && results.GetArrayLength() > 0)
            {
                var first = results[0];
                if (first.TryGetProperty("image", out var img) && img.ValueKind != JsonValueKind.Null)
                {
                    var imgUrl = img.GetProperty("super_url").GetString();
                    if (!string.IsNullOrEmpty(imgUrl) && await ImageExistsAsync(imgUrl))
                        return imgUrl;
                }
            }
        }
        catch { }
        return null;
    }

    private async Task<bool> ImageExistsAsync(string url)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            return response.IsSuccessStatusCode &&
                   response.Content.Headers.ContentType?.MediaType?.StartsWith("image/") == true;
        }
        catch { }
        return false;
    }

    private static string ToTitleCase(string text)
    {
        var info = CultureInfo.CurrentCulture.TextInfo;
        return info.ToTitleCase(text.ToLower(CultureInfo.CurrentCulture));
    }

    private static GameMetadata BuildMetadata(string name, GamePlatform platform, string? imageUrl)
    {
        return new GameMetadata
        {
            Name = name,
            Description = string.Empty, // Pas de description fabriquée
            Rating = 0,                 // Pas de note inventée
            BackgroundImage = imageUrl,
            Genres = new List<string>(), // Pas de genre inventé
            Developers = new List<string>(),
            Publishers = new List<string>()
        };
    }

    private static string CleanGameName(string name)
    {
        var clean = System.Text.RegularExpressions.Regex.Replace(name, @"\[.*?\]", "");
        clean = System.Text.RegularExpressions.Regex.Replace(clean, @"[_-]+", " ");
        clean = System.Text.RegularExpressions.Regex.Replace(clean, @"\s+", " ").Trim();
        return clean;
    }
}

public sealed class GameMetadata
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public double Rating { get; set; }
    public int Metacritic { get; set; }
    public DateTime? ReleaseDate { get; set; }
    public string? BackgroundImage { get; set; }
    public string? Website { get; set; }
    public List<string> Genres { get; set; } = new();
    public List<string> Platforms { get; set; } = new();
    public List<string> Developers { get; set; } = new();
    public List<string> Publishers { get; set; } = new();
    public List<string> Screenshots { get; set; } = new();
}
