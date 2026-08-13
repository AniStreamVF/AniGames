using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AniGames.App.Services;
using AniGames.Core.Models;
using AniGames.WiiU;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

// ═══════════════════════════════════════════════════════════════════
//  ShopGameViewModel — carte d'un jeu dans le eShop
// ═══════════════════════════════════════════════════════════════════

public sealed partial class ShopGameViewModel : ObservableObject
{
    // HttpClient statique partagé — User-Agent descriptif OBLIGATOIRE pour Wikidata
    private static readonly HttpClient SharedHttp;
    private static readonly string LogPath;

    /// <summary>Cache global des covers par URL (bytes téléchargés une seule fois, partagé entre toutes les tuiles/sections/pages).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Task<byte[]?>> SharedCoverBytes =
        new();

    // Flavor eShop : prix, promos, dates, popularité (déterministe par titre)
    public string PriceText => Game.Price <= 1 ? "FREE" : $"${Game.Price:0.00}";
    public string DiscountText { get; }
    public string OldPriceText { get; }
    public bool ShowDeal { get; }
    public string ReleaseText { get; }
    public string DownloadsText { get; }
    [ObservableProperty] private bool isComingSoon;

    private static int StableHash(string s)
    {
        unchecked
        {
            int h = 17;
            foreach (var c in s) h = h * 31 + c;
            return Math.Abs(h);
        }
    }

    static ShopGameViewModel()
    {
        SharedHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        SharedHttp.DefaultRequestHeaders.UserAgent.Clear();
        SharedHttp.DefaultRequestHeaders.UserAgent.ParseAdd(
            "AniGames/1.0 (https://anigames.local; contact@anigames.local)");
        SharedHttp.DefaultRequestHeaders.Accept.Clear();
        SharedHttp.DefaultRequestHeaders.Accept.ParseAdd("application/json, */*;q=0.8");

        LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AniGames", "cover_debug.log");
        try
        {
            var dir = Path.GetDirectoryName(LogPath)!;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(LogPath, $"=== Cover Debug Log — {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===\n");
        }
        catch { LogPath = string.Empty; }
    }

    public Game Game { get; }

    [ObservableProperty] private ImageSource? cover;
    [ObservableProperty] private bool isDownloaded;
    [ObservableProperty] private bool isDownloading;
    [ObservableProperty] private double downloadProgress;
    [ObservableProperty] private string downloadStatusText = string.Empty;

    public string Title => Game.Title;
    public string PlatformShort => PlatformCatalog.GetShortCode(Game.Platform);
    public string PlatformColor => PlatformCatalog.GetBadgeColor(Game.Platform);
    public string Genre => Game.Genre;
    public string Description => Game.Description;
    public string Region { get; }
    public string TitleId { get; }
    public bool IsWiiU => Game.Platform == GamePlatform.WiiU;

    public bool ShowDownloadBtn => !IsDownloaded && !IsDownloading;

    partial void OnIsDownloadedChanged(bool value) => OnPropertyChanged(nameof(ShowDownloadBtn));
    partial void OnIsDownloadingChanged(bool value) => OnPropertyChanged(nameof(ShowDownloadBtn));

    public ShopGameViewModel(Game game, string? region = null, string? titleId = null)
    {
        Game = game;
        Region = region ?? string.Empty;
        TitleId = titleId ?? string.Empty;
        var h = StableHash(game.Title);
        var disc = 10 + h % 40;
        DiscountText = $"-{disc}%";
        OldPriceText = game.Price > 1 ? $"${game.Price * (100 + disc) / 100m:0.00}" : string.Empty;
        ShowDeal = game.Price > 1;
        ReleaseText = DateTime.Now.AddDays(20 + h % 200).ToString("MMM d");
        var dl = 800 + h % 24000;
        DownloadsText = dl >= 1000 ? $"{dl / 1000.0:0.0}K" : dl.ToString();
    }

    // ────────────────────────────────────────────────────────────
    //  Wikidata cover loading (structured game database)
    // ────────────────────────────────────────────────────────────

    private static void Log(string msg)
    {
        try
        {
            if (string.IsNullOrEmpty(LogPath)) return;
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    /// <summary>GET avec retry automatique sur 429 (rate limit Wikidata).</summary>
    private static async Task<string> GetStringWithRetryAsync(string url, int maxRetries = 3)
    {
        for (int attempt = 0; attempt <= maxRetries; attempt++)
        {
            try
            {
                return await SharedHttp.GetStringAsync(url);
            }
            catch (HttpRequestException ex) when (ex.Message.Contains("429") && attempt < maxRetries)
            {
                var delay = (attempt + 1) * 2000;
                Log($"  ⏳ 429 rate limit, retry dans {delay / 1000}s...");
                await Task.Delay(delay);
            }
        }
        return await SharedHttp.GetStringAsync(url); // dernier attempt sans catch
    }

    public async Task LoadCoverAsync()
    {
        if (!string.IsNullOrEmpty(Game.CoverUrl))
        {
            await SetCoverFromUrlAsync(Game.CoverUrl);
            return;
        }

        try
        {
            var title = Game.Title;
            Log($"=== Searching cover: {title} ===");

            // Wikidata: search → P18 (image Commons)
            try
            {
                var wikidataImg = await TryWikidataCoverAsync(title);
                if (!string.IsNullOrEmpty(wikidataImg))
                {
                    Log($"  ✓ Wikidata: {wikidataImg}");
                    await SetCoverFromUrlAsync(wikidataImg);
                    return;
                }
                Log($"  ✗ Wikidata: pas d'image");
            }
            catch (Exception ex) { Log($"  ✗ Wikidata: {ex.Message}"); }

            Log($"  ✗✗ AUCUNE image trouvée pour: {title}");
        }
        catch (Exception ex)
        {
            Log($"  ERROR: {ex.Message}");
        }
    }

    /// <summary>Wikidata: search → P18 (image) → Commons URL (sans clé API).</summary>
    private async Task<string?> TryWikidataCoverAsync(string gameTitle)
    {
        // 1) Search for the entity
        var searchUrl = $"https://www.wikidata.org/w/api.php?action=wbsearchentities&search={Uri.EscapeDataString(gameTitle)}&language=en&format=json";
        var searchJson = await GetStringWithRetryAsync(searchUrl);
        using var searchDoc = JsonDocument.Parse(searchJson);

        var results = searchDoc.RootElement.GetProperty("search");
        if (results.GetArrayLength() == 0) return null;

        var entityId = results[0].GetProperty("id").GetString();
        if (string.IsNullOrEmpty(entityId)) return null;

        // 2) Get P18 (image) claim
        var claimsUrl = $"https://www.wikidata.org/w/api.php?action=wbgetclaims&entity={entityId}&property=P18&format=json";
        var claimsJson = await GetStringWithRetryAsync(claimsUrl);
        using var claimsDoc = JsonDocument.Parse(claimsJson);

        var claims = claimsDoc.RootElement.GetProperty("claims");
        if (!claims.TryGetProperty("P18", out var p18) || p18.GetArrayLength() == 0)
            return null;

        var fileName = p18[0].GetProperty("mainsnak")
                           .GetProperty("datavalue")
                           .GetProperty("value")
                           .GetString();
        if (string.IsNullOrEmpty(fileName)) return null;

        // 3) Convert filename to Commons URL
        var encodedName = Uri.EscapeDataString(fileName.Replace(" ", "_"));
        return $"https://commons.wikimedia.org/wiki/Special:FilePath/{encodedName}?width=400";
    }

    /// <summary>Télécharge (avec cache partagé par URL) puis crée BitmapImage sur le thread UI.</summary>
    private async Task SetCoverFromUrlAsync(string imageUrl)
    {
        try
        {
            // Cache global par URL : un seul téléchargement pour toutes les tuiles/sections/pages
            var bytes = await SharedCoverBytes.GetOrAdd(imageUrl,
                url => SharedHttp.GetByteArrayAsync(url).ContinueWith(t =>
                    (byte[]?)(t.IsCompletedSuccessfully && t.Result is { Length: > 0 } ? t.Result : null)));
            if (bytes == null || bytes.Length == 0)
            {
                Log($"  ⚠ Bytes vides pour: {imageUrl}");
                return;
            }

            // Créer BitmapImage sur le thread UI
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    var ms = new MemoryStream(bytes);
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.StreamSource = ms;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 280;
                    bmp.EndInit();
                    bmp.Freeze();
                    Game.CoverUrl = imageUrl;
                    Cover = bmp;
                    Log($"  ✓ BitmapImage créé ({bmp.PixelWidth}x{bmp.PixelHeight})");
                }
                catch (Exception ex)
                {
                    Log($"  ✗ BitmapImage failed: {ex.Message}");
                    // Fallback: ArtworkService avec l'URL
                    try
                    {
                        var fallback = ArtworkService.GetCover(imageUrl, Game.Title);
                        if (fallback != null)
                        {
                            Game.CoverUrl = imageUrl;
                            Cover = fallback;
                        }
                    }
                    catch { }
                }
            });
        }
        catch (Exception ex)
        {
            Log($"  ✗ Download failed: {ex.Message}");
        }
    }
}

// ═══════════════════════════════════════════════════════════════════
//  ShopViewModel — contrôleur principal du eShop
// ═══════════════════════════════════════════════════════════════════

public sealed partial class ShopViewModel : ObservableObject
{
    private readonly HttpClient _httpClient = new();
    private List<WiiUTitleKey> _wiiUCatalog = new();
    private bool _wiiUCatalogLoaded;

    // ── Navigation ──
    public ObservableCollection<ShopCategoryViewModel> Categories { get; } = new();
    public ObservableCollection<ShopSidebarItem> SidebarItems { get; } = new();

    [ObservableProperty] private ShopCategoryViewModel? activeCategory;
    [ObservableProperty] private string searchQuery = string.Empty;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private string statusMessage = string.Empty;
    [ObservableProperty] private bool keyDialogOpen;
    [ObservableProperty] private string keyEntry = string.Empty;

    // ── Sections eShop ──
    [ObservableProperty] private ShopSection activeSection = ShopSection.Featured;
    public string ActiveSectionLabel => ActiveSection switch
    {
        ShopSection.Featured => "Featured",
        ShopSection.Search => "Search",
        ShopSection.NewReleases => "New Releases",
        ShopSection.ComingSoon => "Coming Soon",
        ShopSection.Charts => "Charts",
        _ => "Great Deals"
    };
    public bool IsFeaturedVisible => ActiveSection == ShopSection.Featured;
    public bool IsSearchVisible => ActiveSection == ShopSection.Search;
    public bool IsNewReleasesVisible => ActiveSection == ShopSection.NewReleases;
    public bool IsComingSoonVisible => ActiveSection == ShopSection.ComingSoon;
    public bool IsChartsVisible => ActiveSection == ShopSection.Charts;
    public bool IsDealsVisible => ActiveSection == ShopSection.Deals;
    public bool IsSearchSection => ActiveSection == ShopSection.Search;

    [ObservableProperty] private int searchResultsCount;
    public bool HasSearchResults => SearchResultsCount > 0;
    public bool HasNoResults => !IsLoading && SearchResultsCount == 0 && !string.IsNullOrWhiteSpace(SearchQuery);

    // ── Contenu par section ──
    public ObservableCollection<ShopGameViewModel> NewReleases { get; } = new();
    public ObservableCollection<ShopGameViewModel> ComingSoonItems { get; } = new();
    public ObservableCollection<ChartEntryViewModel> ChartEntries { get; } = new();
    public ObservableCollection<ShopGameViewModel> DealItems { get; } = new();

    // ── Catalogue ──
    public ObservableCollection<ShopGameViewModel> Games { get; } = new();
    public ObservableCollection<ShopGameRow> GameRows { get; } = new();

    // ── Catalogue REG-Vault (toutes consoles) ──
    private readonly Dictionary<GamePlatform, List<Game>> _vaultByPlatform = new();
    private bool _vaultLoading;
    private bool _vaultLoaded;

    [ObservableProperty] private ShopGameViewModel? featuredGame;

    // ── Wii U ──
    [ObservableProperty] private int wiiURegionFilterIndex;
    [ObservableProperty] private int wiiUPage;
    [ObservableProperty] private int wiiUTotalPages = 1;
    [ObservableProperty] private int totalCatalogCount;

    private const int PageSize = 30;
    private List<WiiUTitleKey> _filteredWiiUCatalog = new();
    private readonly SemaphoreSlim _metadataSemaphore = new(6); // 6 requêtes covers en parallèle
    private readonly Dictionary<string, ShopGameViewModel> _wiiUGamesByTitleId = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ImageSource> _coverCache = new();
    private CancellationTokenSource? _searchCts;

    // ── Téléchargement ──
    [ObservableProperty] private bool isDownloading;
    [ObservableProperty] private double downloadProgress;
    [ObservableProperty] private string downloadStatusText = string.Empty;
    private bool _downloading;

    // ── Filtres plateforme ──
    private int _platformFilterIndex;
    public int PlatformFilterIndex
    {
        get => _platformFilterIndex;
        set
        {
            if (SetProperty(ref _platformFilterIndex, value))
            {
                ActiveCategory = Categories[value];
            }
        }
    }

    public bool IsWiiUSelected => ActiveCategory?.Platform == GamePlatform.WiiU;

    /// <summary>Vrai si la catégorie active est une console du catalogue REG-Vault (ou Wii U) → pagination affichée.</summary>
    public bool ShowPagination => IsWiiUSelected || IsVaultSelected;

    public bool IsVaultSelected => ActiveCategory?.Platform is GamePlatform p && _vaultByPlatform.ContainsKey(p);

    partial void OnSearchQueryChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        _ = DebouncedSearchAsync(token);
    }

    private async Task DebouncedSearchAsync(CancellationToken ct)
    {
        try { await Task.Delay(400, ct); }
        catch (TaskCanceledException) { return; }
        if (ct.IsCancellationRequested) return;
        WiiUPage = 0;
        Rebuild();
    }
    partial void OnWiiURegionFilterIndexChanged(int value) { WiiUPage = 0; Rebuild(); }

    public ShopViewModel()
    {
        Categories.Add(new ShopCategoryViewModel { Label = "Wii U", Platform = GamePlatform.WiiU });
        Categories.Add(new ShopCategoryViewModel { Label = "Switch", Platform = GamePlatform.Switch });
        Categories.Add(new ShopCategoryViewModel { Label = "Wii", Platform = GamePlatform.Wii });
        Categories.Add(new ShopCategoryViewModel { Label = "3DS", Platform = GamePlatform.ThreeDS });
        Categories.Add(new ShopCategoryViewModel { Label = "GameCube", Platform = GamePlatform.GameCube });
        Categories.Add(new ShopCategoryViewModel { Label = "N64", Platform = GamePlatform.N64 });
        Categories.Add(new ShopCategoryViewModel { Label = "SNES", Platform = GamePlatform.SNES });
        Categories.Add(new ShopCategoryViewModel { Label = "NES", Platform = GamePlatform.NES });
        Categories.Add(new ShopCategoryViewModel { Label = "GBA", Platform = GamePlatform.GBA });
        Categories.Add(new ShopCategoryViewModel { Label = "Game Boy", Platform = GamePlatform.GB });
        Categories.Add(new ShopCategoryViewModel { Label = "Megadrive", Platform = GamePlatform.Genesis });
        Categories.Add(new ShopCategoryViewModel { Label = "Dreamcast", Platform = GamePlatform.Dreamcast });
        Categories.Add(new ShopCategoryViewModel { Label = "PS3", Platform = GamePlatform.PS3 });
        Categories.Add(new ShopCategoryViewModel { Label = "PS2", Platform = GamePlatform.PS2 });
        Categories.Add(new ShopCategoryViewModel { Label = "PS1", Platform = GamePlatform.PS1 });
        Categories.Add(new ShopCategoryViewModel { Label = "PSP", Platform = GamePlatform.PSP });

        ActiveCategory = Categories[0]; // Wii U par défaut

        // Catalogue toutes consoles (REG-Vault) — chargement en arrière-plan, cache disque 7 j
        _ = LoadVaultCatalogAsync();

        SidebarItems.Add(new ShopSidebarItem { Label = "Featured", Glyph = "\uE80F" });
        SidebarItems.Add(new ShopSidebarItem { Label = "Search", Glyph = "\uE721" });
        SidebarItems.Add(new ShopSidebarItem { Label = "New Releases", Glyph = "\uE823" });
        SidebarItems.Add(new ShopSidebarItem { Label = "Coming Soon", Glyph = "\uE7F3" });
        SidebarItems.Add(new ShopSidebarItem { Label = "Charts", Glyph = "\uE734" });
        SidebarItems.Add(new ShopSidebarItem { Label = "Great Deals", Glyph = "\uE8EC" });
        SyncSidebar();
    }

    partial void OnActiveSectionChanged(ShopSection value)
    {
        SyncSidebar();
        OnPropertyChanged(nameof(ActiveSectionLabel));
        OnPropertyChanged(nameof(IsFeaturedVisible));
        OnPropertyChanged(nameof(IsSearchVisible));
        OnPropertyChanged(nameof(IsNewReleasesVisible));
        OnPropertyChanged(nameof(IsComingSoonVisible));
        OnPropertyChanged(nameof(IsChartsVisible));
        OnPropertyChanged(nameof(IsDealsVisible));
        OnPropertyChanged(nameof(IsSearchSection));
        OnPropertyChanged(nameof(IsWiiUSelected));
        OnPropertyChanged(nameof(IsVaultSelected));
        OnPropertyChanged(nameof(ShowPagination));
        RebuildSections();
        AppServices.Focus.RequestRebuild();
    }

    private void SyncSidebar()
    {
        for (int i = 0; i < SidebarItems.Count; i++)
            SidebarItems[i].IsSelected = i == (int)ActiveSection;
    }

    [RelayCommand] private void SelectSection(ShopSidebarItem item)
    {
        var idx = SidebarItems.IndexOf(item);
        if (idx >= 0) ActiveSection = (ShopSection)idx;
    }

    /// <summary>LB / RB : change de section eShop.</summary>
    public void CycleSection(int delta)
    {
        var total = Enum.GetValues<ShopSection>().Length;
        var next = (int)ActiveSection + delta;
        while (next < 0) next += total;
        next %= total;
        ActiveSection = (ShopSection)next;
    }

    private void RebuildSections()
    {
        // Limité aux jeux visibles (page courante) pour la fluidité — sections eShop façon console
        NewReleases.Clear();
        foreach (var g in Games.OrderByDescending(x => x.Game.ReleaseYear).ThenBy(x => x.Title))
            NewReleases.Add(g);

        ComingSoonItems.Clear();
        foreach (var g in Games) { g.IsComingSoon = false; }
        foreach (var g in Games.Take(24))
        {
            g.IsComingSoon = true;
            ComingSoonItems.Add(g);
        }

        ChartEntries.Clear();
        int rank = 1;
        foreach (var g in Games)
        {
            ChartEntries.Add(new ChartEntryViewModel { Rank = rank++, Game = g });
            if (rank > 30) break;
        }

        DealItems.Clear();
        foreach (var g in Games.Where(x => x.ShowDeal).Take(30))
            DealItems.Add(g);
    }

    partial void OnActiveCategoryChanged(ShopCategoryViewModel? value)
    {
        _platformFilterIndex = Categories.IndexOf(value!);
        OnPropertyChanged(nameof(IsWiiUSelected));
        OnPropertyChanged(nameof(IsVaultSelected));
        OnPropertyChanged(nameof(ShowPagination));
        WiiUPage = 0;
        Rebuild();
        AppServices.Focus.RequestRebuild();
    }

    // ────────────────────────────────────────────────────────────
    //  Commandes
    // ────────────────────────────────────────────────────────────

    [RelayCommand] private void SelectCategory(ShopCategoryViewModel c) => ActiveCategory = c;
    [RelayCommand] private void Back() => AppServices.Navigation.Back();
    [RelayCommand] private void OpenDownloads() => AppServices.Navigation.Navigate(AppSection.Downloads);

    [RelayCommand] private void OpenKeyDialog()
    {
        KeyEntry = string.Empty;
        KeyDialogOpen = true;
    }

    [RelayCommand] private void CloseKeyDialog() => KeyDialogOpen = false;

    [RelayCommand]
    private void RedeemKey()
    {
        var key = KeyEntry.Trim();
        if (key.Length < 16)
        {
            ToastService.Instance.Warning("Invalid Key", "The key must contain at least 16 characters.");
            return;
        }
            ToastService.Instance.Info("Activation unavailable",
            "No key validation service is configured for this build.");
        KeyDialogOpen = false;
    }

    [RelayCommand]
    private void WiiUNextPage()
    {
        if (WiiUPage < WiiUTotalPages - 1) { WiiUPage++; Rebuild(); }
    }

    [RelayCommand]
    private void WiiUPrevPage()
    {
        if (WiiUPage > 0) { WiiUPage--; Rebuild(); }
    }

    // ────────────────────────────────────────────────────────────
    //  Rebuild — dispatch par plateforme
    // ────────────────────────────────────────────────────────────

    public void Rebuild()
    {
        Games.Clear();

        if (ActiveCategory?.Platform == GamePlatform.WiiU)
            _ = RebuildWiiUCatalogAsync();
        else if (ActiveCategory?.Platform is GamePlatform p && _vaultByPlatform.ContainsKey(p))
            RebuildFromVault(p);
        else
            RebuildFromRepository();
    }

    // ────────────────────────────────────────────────────────────
    //  Catalogue toutes consoles — REG-Vault (API REST, cache disque)
    // ────────────────────────────────────────────────────────────

    private async Task LoadVaultCatalogAsync()
    {
        if (_vaultLoaded || _vaultLoading) return;
        _vaultLoading = true;
        try
        {
            StatusMessage = "Loading all-console catalog...";
            foreach (var kv in RegVaultService.SystemMap)
            {
                try
                {
                    var infos = await RegVaultService.GetSystemGamesAsync(kv.Key);
                    if (infos.Count == 0) continue;

                    var platform = kv.Value;
                    if (!_vaultByPlatform.TryGetValue(platform, out var list))
                        _vaultByPlatform[platform] = list = new List<Game>();

                    foreach (var i in infos)
                    {
                        if (string.IsNullOrWhiteSpace(i.TitleEn)) continue;
                        list.Add(new Game
                        {
                            Title = i.TitleEn,
                            Platform = platform,
                            Genre = i.Genre is { Length: > 0 } ? string.Join(", ", i.Genre) : "Retro",
                            Description = i.DescriptionHint,
                            Developer = i.Developer,
                            Publisher = i.Publisher,
                            ReleaseYear = i.Year ?? 0,
                            CoverColor = PlatformCatalog.GetBadgeColor(platform),
                            CoverUrl = i.HasBoxFront == 1 && !string.IsNullOrEmpty(i.RomHash)
                                ? RegVaultService.GetCoverUrl(kv.Key, i.RomHash)
                                : null,
                        });
                    }
                }
                catch (Exception ex)
                {
                    ToastService.Instance.Warning("Catalog",
                        $"Failed to load {kv.Key}: {ex.Message}");
                }
            }

            _vaultLoaded = true;
            var total = _vaultByPlatform.Values.Sum(l => l.Count);
            StatusMessage = $"{total} games available";
            if (ActiveCategory?.Platform is GamePlatform p && _vaultByPlatform.ContainsKey(p))
                Rebuild();
        }
        finally
        {
            _vaultLoading = false;
        }
    }

    private void RebuildFromVault(GamePlatform platform)
    {
        if (!_vaultByPlatform.TryGetValue(platform, out var catalog) || catalog.Count == 0)
        {
            RebuildFromRepository();
            return;
        }

        IEnumerable<Game> filtered = catalog;
        if (!string.IsNullOrWhiteSpace(SearchQuery))
            filtered = filtered.Where(g => g.Title.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase));

        var list = filtered.OrderBy(g => g.Title).ToList();
        TotalCatalogCount = list.Count;
        WiiUTotalPages = Math.Max(1, (int)Math.Ceiling(list.Count / (double)PageSize));
        if (WiiUPage >= WiiUTotalPages) WiiUPage = 0;

        var pageItems = list.Skip(WiiUPage * PageSize).Take(PageSize).ToList();
        foreach (var g in pageItems)
        {
            var vm = new ShopGameViewModel(g);
            // Réinjecter la cover depuis le cache instantanément (pas de re-téléchargement)
            if (!string.IsNullOrEmpty(g.CoverUrl) && _coverCache.TryGetValue(g.CoverUrl, out var cachedCover))
                vm.Cover = cachedCover;
            Games.Add(vm);
        }

        FeaturedGame = Games.FirstOrDefault();
        SearchResultsCount = Games.Count;
        OnPropertyChanged(nameof(HasSearchResults));
        OnPropertyChanged(nameof(HasNoResults));
        RebuildSections();

        GameRows.Clear();
        if (Games.Count > 0)
        {
            var allRow = new ShopGameRow { Title = "All Games" };
            foreach (var g in Games) allRow.Games.Add(g);
            GameRows.Add(allRow);

            var featured = Games.Take(5).ToList();
            if (featured.Count > 0)
            {
                var featRow = new ShopGameRow { Title = "Featured" };
                foreach (var g in featured) featRow.Games.Add(g);
                GameRows.Add(featRow);
            }
        }
        OnPropertyChanged(nameof(GameRows));

        // Covers en arrière-plan (REG-Vault box_front) — 6 en parallèle
        var needsCover = Games.Where(g => g.Cover == null).ToList();
        if (needsCover.Count > 0)
        {
            StatusMessage = "Loading box art...";
            _ = Task.Run(async () =>
            {
                var tasks = needsCover.Select(async vm =>
                {
                    await _metadataSemaphore.WaitAsync();
                    try
                    {
                        await vm.LoadCoverAsync();
                        if (vm.Cover != null && !string.IsNullOrEmpty(vm.Game.CoverUrl))
                            _coverCache[vm.Game.CoverUrl] = vm.Cover;
                    }
                    finally { _metadataSemaphore.Release(); }
                }).ToList();
                await Task.WhenAny(Task.WhenAll(tasks), Task.Delay(30_000));
            });
        }
    }

    private void RebuildFromRepository()
    {
        var all = AppServices.Repository.GetAllGames();
        IEnumerable<Game> list = all.Where(g => !g.InLibrary && !g.IsInstalled);

        if (ActiveCategory?.Platform is GamePlatform p)
            list = list.Where(g => g.Platform == p);

        if (!string.IsNullOrWhiteSpace(SearchQuery))
            list = list.Where(g => g.Title.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase));

        foreach (var g in list.OrderBy(g => g.Title))
            Games.Add(new ShopGameViewModel(g));

        FeaturedGame = Games.FirstOrDefault();
        TotalCatalogCount = Games.Count;
        SearchResultsCount = Games.Count;
        OnPropertyChanged(nameof(HasSearchResults));
        OnPropertyChanged(nameof(HasNoResults));
        RebuildSections();

        GameRows.Clear();
        if (Games.Count > 0)
        {
            var allRow = new ShopGameRow { Title = "All Games" };
            foreach (var g in Games) allRow.Games.Add(g);
            GameRows.Add(allRow);

            var featured = Games.Take(5).ToList();
            if (featured.Count > 0)
            {
                var featRow = new ShopGameRow { Title = "Featured" };
                foreach (var g in featured) featRow.Games.Add(g);
                GameRows.Add(featRow);
            }
        }
        OnPropertyChanged(nameof(GameRows));
    }

    // ────────────────────────────────────────────────────────────
    //  Catalogue Wii U (vault.titlekeys.ovh)
    // ────────────────────────────────────────────────────────────

    private async Task LoadWiiUCatalogAsync()
    {
        if (_wiiUCatalogLoaded) return;

        try
        {
            IsLoading = true;
            StatusMessage = "Chargement du catalogue Wii U...";
            _wiiUCatalog = (await AppServices.WiiUTitleKeyService.GetTitleKeysAsync()).ToList();
            _wiiUCatalogLoaded = true;
            TotalCatalogCount = _wiiUCatalog.Count;
            StatusMessage = $"{_wiiUCatalog.Count} jeux disponibles";
        }
        catch (Exception ex)
        {
            StatusMessage = "Erreur de chargement";
            ToastService.Instance.Error("Erreur catalogue",
                $"Impossible de charger le catalogue Wii U : {ex.Message}");
        }
        finally { /* IsLoading reste true jusqu'à la fin du chargement des covers */ }
    }

    private async Task RebuildWiiUCatalogAsync()
    {
        // Catalogue déjà en mémoire → filtre rapide sans overlay
        if (_wiiUCatalogLoaded)
        {
            BuildGameList();
            return;
        }

        // Premier chargement → overlay complet
        IsLoading = true;
        try
        {
            await LoadWiiUCatalogAsync();
            if (_wiiUCatalog.Count == 0) return;
            BuildGameList();
        }
        finally
        {
            IsLoading = false;
            StatusMessage = $"{_wiiUCatalog.Count} jeux disponibles";
        }
    }

    private void BuildGameList()
    {
        Games.Clear();

        var regionFilters = new[] { "ALL", "USA", "EUR", "JPN" };
        var selectedRegion = regionFilters[Math.Clamp(WiiURegionFilterIndex, 0, 3)];

        IEnumerable<WiiUTitleKey> filtered = _wiiUCatalog;

        // Filtrer les jeux sans vrai nom (TitleId seulement)
        filtered = filtered.Where(k => !string.IsNullOrWhiteSpace(k.Name));

        if (selectedRegion != "ALL")
            filtered = filtered.Where(k => k.Region == selectedRegion);

        if (!string.IsNullOrWhiteSpace(SearchQuery))
            filtered = filtered.Where(k =>
                k.Name!.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase));

        filtered = filtered.OrderBy(k => k.Name);

        _filteredWiiUCatalog = filtered.ToList();
        WiiUTotalPages = Math.Max(1, (int)Math.Ceiling(_filteredWiiUCatalog.Count / (double)PageSize));
        if (WiiUPage >= WiiUTotalPages) WiiUPage = 0;

        var pageItems = _filteredWiiUCatalog.Skip(WiiUPage * PageSize).Take(PageSize);

        foreach (var tk in pageItems)
        {
            var game = new Game
            {
                Title = tk.Name!,
                Platform = GamePlatform.WiiU,
                Genre = "Wii U",
                CoverColor = GetRegionColor(tk.Region),
                Description = $"Title ID: {tk.TitleId}\nRegion: {tk.Region ?? "N/A"}",
            };
            var vm = new ShopGameViewModel(game, tk.Region, tk.TitleId);
            if (_wiiUGamesByTitleId.TryGetValue(tk.TitleId, out var existing))
            {
                vm.IsDownloaded = existing.IsDownloaded;
                vm.DownloadProgress = existing.DownloadProgress;
                vm.DownloadStatusText = existing.DownloadStatusText;
            }
            // Couverture colorée immédiate (placeholder visuel)
            vm.Cover = ArtworkService.GetCover(game.CoverColor, game.Title);
            // Restaurer la cover depuis le cache si déjà chargée
            if (_coverCache.TryGetValue(tk.TitleId, out var cachedCover))
                vm.Cover = cachedCover;
            _wiiUGamesByTitleId[tk.TitleId] = vm;
            Games.Add(vm);
        }

        FeaturedGame = Games.FirstOrDefault();
        SearchResultsCount = Games.Count;
        OnPropertyChanged(nameof(HasSearchResults));
        OnPropertyChanged(nameof(HasNoResults));
        RebuildSections();

        // Charger les covers en parallèle (6 à la fois) pour les jeux sans cache
        var needsCover = Games.Where(g => string.IsNullOrEmpty(g.Game.CoverUrl)).ToList();
        if (needsCover.Count > 0)
        {
            StatusMessage = "Chargement des illustrations...";
            _ = Task.Run(async () =>
            {
                var tasks = needsCover.Select(async vm =>
                {
                    await _metadataSemaphore.WaitAsync();
                    try
                    {
                        await vm.LoadCoverAsync();
                        if (vm.Cover != null && !string.IsNullOrEmpty(vm.TitleId))
                            _coverCache[vm.TitleId] = vm.Cover;
                    }
                    finally
                    {
                        _metadataSemaphore.Release();
                    }
                }).ToList();

                await Task.WhenAny(Task.WhenAll(tasks), Task.Delay(30_000));
            });
        }
        else
        {
            StatusMessage = $"{_wiiUCatalog.Count} jeux disponibles";
        }

        GameRows.Clear();
        if (Games.Count > 0)
        {
            var allRow = new ShopGameRow { Title = "All Games" };
            foreach (var g in Games) allRow.Games.Add(g);
            GameRows.Add(allRow);

            var featured = Games.Take(5).ToList();
            if (featured.Count > 0)
            {
                var featRow = new ShopGameRow { Title = "Featured" };
                foreach (var g in featured) featRow.Games.Add(g);
                GameRows.Add(featRow);
            }
        }
        OnPropertyChanged(nameof(GameRows));
    }

    // ────────────────────────────────────────────────────────────
    //  Téléchargement — dispatch
    // ────────────────────────────────────────────────────────────

    [RelayCommand]
    private void Install(ShopGameViewModel? card)
    {
        if (card?.Game == null || _downloading) return;

        if (card.Game.Platform == GamePlatform.WiiU)
            _ = StartWiiUDownloadAsync(card);
        else if (card.Game.Platform == GamePlatform.Switch)
            _ = StartSwitchDownloadAsync(card);
        else
            ShowManualInstallHint(card);
    }

    private void ShowManualInstallHint(ShopGameViewModel card)
    {
        var romsFolder = Path.Combine(AppServices.Ui.StorageRoot, "ROMs",
            PlatformCatalog.GetDisplayName(card.Game.Platform));
        ToastService.Instance.Info("Manual Installation",
            $"Place the ROM for {card.Title} in \"{romsFolder}\" then run a scan from Settings.");
    }

    // ────────────────────────────────────────────────────────────
    //  Wii U — Téléchargement NUS complet (comme Wii U USB Helper)
    //  vault.titlekeys.ovh → TMD/NUS → CDecrypt → ROMs
    // ────────────────────────────────────────────────────────────

    private async Task StartWiiUDownloadAsync(ShopGameViewModel card)
    {
        if (_downloading) return;
        _downloading = true;
        string? tempDir = null;

        try
        {
            card.IsDownloading = true;
            card.DownloadStatusText = "Preparing...";
            IsDownloading = true;

            // 1) Charger le catalogue si nécessaire
            if (!_wiiUCatalogLoaded)
                await LoadWiiUCatalogAsync();

            // 2) Trouver la title key
            var titleKey = _wiiUCatalog.FirstOrDefault(k =>
                k.TitleId.Equals(card.TitleId, StringComparison.OrdinalIgnoreCase)
                || (k.Name != null && k.Name.Equals(card.Title, StringComparison.OrdinalIgnoreCase)));

            if (titleKey == null)
            {
                ToastService.Instance.Error("Game not found",
                    $"No key found for {card.Title}");
                return;
            }

            // 3) Dossier temporaire
            tempDir = Path.Combine(Path.GetTempPath(), $"wiiu_{titleKey.TitleId}");
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            Directory.CreateDirectory(tempDir);

            // 4) Dossier final dans le dossier configuré
            var finalDir = Path.Combine(AppServices.Ui.StorageRoot, "ROMs", "WiiU",
                SanitizeFileName(card.Title));

            // 5) Télécharger le TMD
            card.DownloadStatusText = "Downloading TMD...";
            var tmdUrl = AppServices.WiiUTitleKeyService.BuildTmdUrl(titleKey.TitleId);
            var tmdBytes = await DownloadBytesStreamingAsync(tmdUrl);
            await File.WriteAllBytesAsync(Path.Combine(tempDir, "title.tmd"), tmdBytes);

            // 6) Parser le TMD
            var contents = ParseTmdContents(tmdBytes);
            if (contents.Count == 0)
            {
                ToastService.Instance.Warning("Warning", "No content found in the TMD.");
                return;
            }

            // 7) Générer le ticket
            GenerateTicketLocally(Path.Combine(tempDir, "title.tik"), titleKey.TitleId, titleKey.TitleKey);

            // 8) Télécharger TOUS les fichiers de contenu
            int downloaded = 0;
            foreach (var c in contents)
            {
                card.DownloadStatusText = $"Fichiers {downloaded + 1}/{contents.Count}";
                card.DownloadProgress = (double)downloaded / contents.Count * 100;
                DownloadProgress = card.DownloadProgress;
                DownloadStatusText = card.DownloadStatusText;

                var contentUrl = AppServices.WiiUTitleKeyService.BuildContentUrl(titleKey.TitleId, c.Id);
                var contentPath = Path.Combine(tempDir, $"{c.Id}.app");
                await DownloadFileStreamingAsync(contentUrl, contentPath);
                downloaded++;
            }

            card.DownloadStatusText = "Decrypting...";
            card.DownloadProgress = 100;
            DownloadStatusText = "Decrypting...";

            // 9) CDecrypt
            var cdecryptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "cdecrypt", "cdecrypt.exe");
            if (!File.Exists(cdecryptPath))
            {
                ToastService.Instance.Error("Erreur", "CDecrypt introuvable.");
                return;
            }

            var decryptOutput = Path.Combine(tempDir, "decrypted");
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = cdecryptPath,
                Arguments = $"\"{tempDir}\" \"{decryptOutput}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = System.Diagnostics.Process.Start(psi);
            if (process == null)
            {
                ToastService.Instance.Error("Error", "Unable to start CDecrypt.");
                return;
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            await stderrTask;

            if (process.ExitCode != 0)
            {
                ToastService.Instance.Error("Decryption failed",
                    $"CDecrypt failed (exit code {process.ExitCode}).");
                return;
            }

            // 10) Vérifier les fichiers déchiffrés
            if (!Directory.Exists(decryptOutput)
                || Directory.GetFiles(decryptOutput, "*", SearchOption.AllDirectories).Length == 0)
            {
                ToastService.Instance.Error("Empty decryption",
                    "CDecrypt produced no output files.");
                return;
            }

            // 11) Déplacer vers le dossier ROMs configuré
            if (Directory.Exists(finalDir)) Directory.Delete(finalDir, true);
            Directory.Move(decryptOutput, finalDir);

            // 12) Marquer comme installé
            var totalSize = contents.Sum(c => c.Size);
            var sizeStr = totalSize > 1024L * 1024 * 1024
                ? $"{totalSize / (1024.0 * 1024 * 1024):F1} Go"
                : $"{totalSize / (1024.0 * 1024):F0} Mo";

            card.IsDownloaded = true;
            card.IsDownloading = false;
            card.DownloadStatusText = "Installed";

            ToastService.Instance.Success("Installation complete",
                $"{card.Title} — {contents.Count} file(s) ({sizeStr}) ready for Wii U.");

            // Persister dans la base si le jeu existe déjà
            var existingGame = AppServices.Repository.GetAllGames()
                .FirstOrDefault(g => g.Title.Equals(card.Title, StringComparison.OrdinalIgnoreCase)
                                  && g.Platform == GamePlatform.WiiU);
            if (existingGame != null)
            {
                existingGame.IsInstalled = true;
                existingGame.InLibrary = true;
                existingGame.RomPath = finalDir;
                AppServices.Repository.UpdateGame(existingGame);
            }
        }
        catch (Exception ex)
        {
            ToastService.Instance.Error("Error",
                $"Unable to download {card.Title}: {ex.Message}");
        }
        finally
        {
            if (tempDir != null)
                try { Directory.Delete(tempDir, true); } catch { }
            IsDownloading = false;
            _downloading = false;
            DownloadProgress = 0;
            DownloadStatusText = string.Empty;
            card.IsDownloading = false;
        }
    }

    // ────────────────────────────────────────────────────────────
    //  Switch — Tinfoil (ghostland.at, etc.)
    // ────────────────────────────────────────────────────────────

    private async Task StartSwitchDownloadAsync(ShopGameViewModel card)
    {
        try
        {
            card.IsDownloading = true;
            card.DownloadStatusText = "Searching catalog...";

            var catalog = await AppServices.SwitchTinfoilParser
                .FetchShopCatalogAsync("https://ghostland.at");

            var gameFile = catalog.FirstOrDefault(f =>
                f.Name != null && f.Name.Contains(card.Game.Title, StringComparison.OrdinalIgnoreCase));

            if (gameFile == null || string.IsNullOrEmpty(gameFile.Url))
            {
                ToastService.Instance.Error("Game not found",
                    $"No file found for {card.Title} in Tinfoil shops");
                return;
            }

            var destinationPath = Path.Combine(AppServices.Ui.StorageRoot, "ROMs", "Switch");
            var fileName = Path.GetFileName(gameFile.Url);

            var download = new Downloader.DownloadItem(
                title: card.Title,
                platform: "Nintendo Switch",
                totalSize: gameFile.Size,
                downloadUrl: gameFile.Url,
                destinationPath: destinationPath,
                fileName: fileName);

            download.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(Downloader.DownloadItem.Status))
                {
                    if (download.Status == Downloader.DownloadStatus.Completed)
                    {
                        card.IsDownloaded = true;
                        card.IsDownloading = false;
                        card.DownloadStatusText = "Installed";

                        var romPath = Path.Combine(destinationPath, fileName);
                        var existing = AppServices.Repository.GetAllGames()
                            .FirstOrDefault(g => g.Title == card.Title && g.Platform == GamePlatform.Switch);
                        if (existing != null)
                        {
                            existing.RomPath = romPath;
                            existing.IsInstalled = true;
                            existing.InLibrary = true;
                            AppServices.Repository.UpdateGame(existing);
                        }

                        Application.Current.Dispatcher.BeginInvoke(() =>
                        {
                            ToastService.Instance.Success("Download complete",
                                $"{card.Title} is ready.");
                        });
                    }
                    else if (download.Status == Downloader.DownloadStatus.Error)
                    {
                        card.IsDownloading = false;
                        card.DownloadStatusText = "Error";
                        Application.Current.Dispatcher.BeginInvoke(() =>
                            ToastService.Instance.Error("Error",
                                $"Download failed for {card.Title}."));
                    }
                }
                else if (e.PropertyName == nameof(Downloader.DownloadItem.ProgressPercentage))
                {
                    card.DownloadProgress = download.ProgressPercentage;
                    card.DownloadStatusText = $"{download.DownloadSpeed:F1} Mo/s";
                }
            };

            AppServices.DownloadManager.AddDownload(download);
            ToastService.Instance.Success("Download started",
                $"{card.Title} has been added to the queue.");
        }
        catch (Exception ex)
        {
            ToastService.Instance.Error("Error",
                $"Unable to start download: {ex.Message}");
        }
        finally
        {
            card.IsDownloading = false;
        }
    }

    // ────────────────────────────────────────────────────────────
    //  Helpers HTTP streaming
    // ────────────────────────────────────────────────────────────

    private async Task<byte[]> DownloadBytesStreamingAsync(string url)
    {
        using var response = await _httpClient.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, url),
            HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    private async Task DownloadFileStreamingAsync(string url, string filePath)
    {
        using var response = await _httpClient.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, url),
            HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync();
        using var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(buffer)) > 0)
            await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead));
    }

    // ────────────────────────────────────────────────────────────
    //  TMD / Ticket parsing
    // ────────────────────────────────────────────────────────────

    private static List<TmdContentInfo> ParseTmdContents(byte[] tmdData)
    {
        var result = new List<TmdContentInfo>();
        if (tmdData.Length < 0xB04) return result;

        var version = tmdData[0x180];
        if (version != 1) return result;

        var contentCount = (int)(tmdData[0x1DE] << 8 | tmdData[0x1DF]);

        for (int i = 0; i < contentCount; i++)
        {
            var offset = 0xB04 + (i * 0x30);
            if (offset + 0x30 > tmdData.Length) break;

            var id = $"{tmdData[offset]:X2}{tmdData[offset + 1]:X2}{tmdData[offset + 2]:X2}{tmdData[offset + 3]:X2}";

            ulong size = 0;
            for (int j = 0; j < 8; j++)
                size = (size << 8) | tmdData[offset + 8 + j];

            result.Add(new TmdContentInfo { Id = id, Size = (long)size });
        }

        return result;
    }

    private static void GenerateTicketLocally(string path, string titleIdHex, string titleKeyHex)
    {
        var ticket = new byte[0x2A1];

        // Signature type: RSA-2048
        ticket[0] = 0x00; ticket[1] = 0x01; ticket[2] = 0x00; ticket[3] = 0x04;

        // Title key at offset 0x1BF
        var titleKeyBytes = Convert.FromHexString(titleKeyHex);
        Array.Copy(titleKeyBytes, 0, ticket, 0x1BF, Math.Min(titleKeyBytes.Length, 16));

        // Title ID at 0x1DC
        var titleIdBytes = Convert.FromHexString(titleIdHex);
        Array.Copy(titleIdBytes, 0, ticket, 0x1DC, Math.Min(titleIdBytes.Length, 8));

        // Ticket version
        ticket[0x1E5] = 0x01;

        File.WriteAllBytes(path, ticket);
    }

    // ────────────────────────────────────────────────────────────
    //  Utilitaires
    // ────────────────────────────────────────────────────────────

    private static string FormatTitleIdAsName(string titleId)
    {
        if (string.IsNullOrWhiteSpace(titleId)) return "Titre inconnu";
        var clean = titleId.TrimStart('0');
        return clean.Length == 0 ? $"Wii U - {titleId}" : $"Wii U - {clean}";
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }

    private static string GetRegionColor(string? region) => region switch
    {
        "USA" => "#E74C3C",
        "EUR" => "#3498DB",
        "JPN" => "#E91E63",
        "ALL" => "#2ECC71",
        _ => "#95A5A6"
    };
}

// ═══════════════════════════════════════════════════════════════════
//  Types helpers
// ═══════════════════════════════════════════════════════════════════

public sealed class ShopCategoryViewModel : ObservableObject
{
    public required string Label { get; init; }
    public GamePlatform? Platform { get; init; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public enum ShopSection { Featured, Search, NewReleases, ComingSoon, Charts, Deals }

public sealed class ShopSidebarItem : ObservableObject
{
    public required string Label { get; init; }
    public required string Glyph { get; init; }
    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class ChartEntryViewModel
{
    public required int Rank { get; init; }
    public required ShopGameViewModel Game { get; init; }
}

public sealed class ShopGameRow : ObservableObject
{
    public required string Title { get; init; }
    public ObservableCollection<ShopGameViewModel> Games { get; init; } = new();
}

internal sealed class TmdContentInfo
{
    public string Id { get; set; } = "";
    public long Size { get; set; }
}
