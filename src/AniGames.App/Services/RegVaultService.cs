using System.IO;
using System.Net.Http;
using System.Text.Json;
using AniGames.Core.Models;

namespace AniGames.App.Services;

/// <summary>Client REST pour REG-Vault — métadonnées rétro-gaming (91k jeux, 99 systèmes, sans clé).
/// Quota gratuit : 1000 requêtes/jour/IP, 100 req/min. Cache disque local obligatoire.</summary>
public static class RegVaultService
{
    private const string BaseUrl = "https://api.regvault.org/api/v1";
    private const int PageLimit = 100;
    private const int CacheTtlDays = 7;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AniGames", "RegVaultCache");

    /// <summary>Systèmes REG-Vault → plateforme AniGames (consoles émulables uniquement).</summary>
    public static readonly IReadOnlyDictionary<string, GamePlatform> SystemMap =
        new Dictionary<string, GamePlatform>
        {
            ["nes"] = GamePlatform.NES,
            ["snes"] = GamePlatform.SNES,
            ["n64"] = GamePlatform.N64,
            ["gamecube"] = GamePlatform.GameCube,
            ["wii"] = GamePlatform.Wii,
            ["wiiu"] = GamePlatform.WiiU,
            ["3ds"] = GamePlatform.ThreeDS,
            ["psx"] = GamePlatform.PS1,
            ["ps2"] = GamePlatform.PS2,
            ["ps3"] = GamePlatform.PS3,
            ["psp"] = GamePlatform.PSP,
            ["dreamcast"] = GamePlatform.Dreamcast,
            ["gb"] = GamePlatform.GB,
            ["gbc"] = GamePlatform.GB,
            ["gba"] = GamePlatform.GBA,
            ["megadrive"] = GamePlatform.Genesis,
        };

    public sealed record VaultGameInfo
    {
        public string? RomHash { get; init; }
        public string? System { get; init; }
        public string? TitleEn { get; init; }
        public int? Year { get; init; }
        public string[]? Genre { get; init; }
        public string? Publisher { get; init; }
        public string? Developer { get; init; }
        public int HasBoxFront { get; init; }
        public int HasManual { get; init; }
        public string? Slug { get; init; }

        /// <summary>Description courte générée depuis les métadonnées du browse.</summary>
        public string DescriptionHint
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(Publisher)) parts.Add($"Published by {Publisher}");
                if (!string.IsNullOrWhiteSpace(Developer)) parts.Add($"Developed by {Developer}");
                if (Year is > 0) parts.Add(Year.Value.ToString());
                return parts.Count > 0 ? string.Join(" • ", parts) : TitleEn ?? "Retro game";
            }
        }
    }

    private sealed class BrowseResponse
    {
        public int? Total { get; set; }
        public List<VaultGameInfo>? Games { get; set; }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static string GetCoverUrl(string system, string romHash) =>
        $"https://api.regvault.org/assets/images/{system}/{romHash}/box_front.webp";

    /// <summary>Tous les jeux d'un système (paginé, rate-limit 100 req/min, cache disque 7 jours).</summary>
    public static async Task<IReadOnlyList<VaultGameInfo>> GetSystemGamesAsync(
        string system, CancellationToken ct = default)
    {
        try { Directory.CreateDirectory(CacheDir); } catch { /* lecture seule : on continue sans cache */ }

        var cachePath = Path.Combine(CacheDir, $"{system}.json");
        var cached = TryLoadCache(cachePath);
        if (cached != null) return cached;

        var all = new List<VaultGameInfo>();
        int page = 1;
        while (true)
        {
            var url = $"{BaseUrl}/browse?system={system}&page={page}&limit={PageLimit}";
            var json = await Http.GetStringAsync(url, ct);
            var resp = JsonSerializer.Deserialize<BrowseResponse>(json, JsonOpts);
            if (resp?.Games == null || resp.Games.Count == 0) break;
            all.AddRange(resp.Games);
            var total = resp.Total ?? all.Count;
            if (all.Count >= total) break;
            page++;
            await Task.Delay(700, ct); // ≤ 100 req/min (quota gratuit)
        }

        TrySaveCache(cachePath, all);
        return all;
    }

    private static IReadOnlyList<VaultGameInfo>? TryLoadCache(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            if (File.GetLastWriteTimeUtc(path).AddDays(CacheTtlDays) < DateTime.UtcNow) return null;
            return JsonSerializer.Deserialize<List<VaultGameInfo>>(File.ReadAllText(path), JsonOpts);
        }
        catch { return null; }
    }

    private static void TrySaveCache(string path, List<VaultGameInfo> games)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(games, JsonOpts)); }
        catch { }
    }
}