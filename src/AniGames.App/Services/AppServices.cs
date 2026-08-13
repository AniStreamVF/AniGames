using System.IO;
using System.Linq;
using AniGames.Data;
using AniGames.Downloader;
using AniGames.Emulators;
using AniGames.Emulators.Ryujinx;
using AniGames.WiiU;
using AniGames.Switch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using System.Net.Http;

namespace AniGames.App.Services;

/// <summary>Conteneur de services singletons de l'application.</summary>
public static class AppServices
{
    public static NavigationService Navigation { get; } = new();
    public static FocusService Focus => FocusService.Instance;
    public static GamepadInputService Input { get; } = new();
    public static GameRepository Repository { get; private set; } = null!;
    public static UiRuntime Ui => UiRuntime.Instance;
    public static UserProfileService UserProfile { get; } = new();
    public static QuickResumeService QuickResume { get; } = new();
    public static StorageService Storage { get; } = new();
    public static ThemeService Theme { get; } = new();
    
    public static DownloadManager DownloadManager { get; private set; } = null!;
    public static TitleKeyService WiiUTitleKeyService { get; private set; } = null!;
    public static TinfoilParser SwitchTinfoilParser { get; private set; } = null!;
    public static GameMetadataService Metadata { get; private set; } = null!;

    // CEMU integration (source: github.com/cemu-project/cemu, MPL 2.0)
    public static CemuHost? CemuHostInstance { get; set; }
    public static CemuConfigService? CemuConfig { get; set; }

    // Lime3DS integration (source: github.com/Lime3DS/Lime3DS, GPL 2.0+)
    // Emulateur 3DS pour Nintendo 3DS
    public static Lime3DSHost? Lime3DSInstance { get; set; }

    // BizHawk integration (source: github.com/TASEmulators/BizHawk, GPL 2.0+)
    // Emulateur C# pur pour NES, SNES, GB, GBA, N64, Genesis, etc.
    public static BizHawkHost? BizHawkInstance { get; set; }

    // Ryujinx integration (source: github.com/Ryujinx/Ryujinx, MIT)
    // Cœur Switch EMBARQUÉ dans AniGames : aucun émulateur externe requis.
    public static RyujinxHost? RyujinxHostInstance { get; set; }

    /// <summary>Initialise les services CEMU si l'emulateur est installe.</summary>
    public static void InitCemuServices()
    {
        try
        {
            var emuDir = Path.Combine(Ui.StorageRoot, "Emulators", "Cemu");
            var cemuExe = Path.Combine(emuDir, "Cemu.exe");
            if (!File.Exists(cemuExe))
            {
                // Chercher dans les sous-dossiers
                var found = Directory.GetFiles(emuDir, "Cemu.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (found != null) emuDir = Path.GetDirectoryName(found)!;
                else return; // CEMU pas installe
            }

            CemuConfig = new CemuConfigService(emuDir);
            CemuHostInstance = new CemuHost(emuDir);
            System.Diagnostics.Debug.WriteLine($"[AppServices] CEMU services initialised dans: {emuDir}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppServices] InitCemuServices error: {ex.Message}");
        }
    }

    /// <summary>Initialise BizHawk pour les consoles retro (NES, SNES, GB, GBA, N64, etc.).</summary>
    public static void InitBizHawk()
    {
        try
        {
            var firmwareDir = Path.Combine(Ui.StorageRoot, "Firmware");
            var saveRamDir = Path.Combine(Ui.StorageRoot, "Saves", "BizHawk");
            BizHawkInstance = new BizHawkHost(firmwareDir, saveRamDir);
            System.Diagnostics.Debug.WriteLine($"[AppServices] BizHawk initialised: firmware={firmwareDir}, saves={saveRamDir}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppServices] InitBizHawk error: {ex.Message}");
        }
    }

    /// <summary>
    /// Initialise le cœur Ryujinx embarqué (Switch). Aucun émulateur externe :
    /// le cœur est compilé dans AniGames, seul un répertoire de données
    /// (système, shaders, clés) est nécessaire.
    /// </summary>
    public static void InitRyujinx()
    {
        try
        {
            var dataDir = Path.Combine(Ui.StorageRoot, "Saves", "Ryujinx");
            Directory.CreateDirectory(dataDir);
            RyujinxHostInstance = new RyujinxHost(dataDir);
            System.Diagnostics.Debug.WriteLine($"[AppServices] Ryujinx initialised: dataDir={dataDir}");

            // prod.keys exigées par les jeux commerciaux : téléchargées si absentes
            // (même principe que les title keys Cemu), en arrière-plan non bloquant.
            var keysPath = Path.Combine(dataDir, "system", "prod.keys");
            if (!File.Exists(keysPath))
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(keysPath)!);
                        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                        client.DefaultRequestHeaders.UserAgent.ParseAdd("AniGames/1.0");
                        foreach (var source in new[]
                        {
                            "https://raw.githubusercontent.com/AfterHrs/prodkeys/main/prod.keys",
                            "https://raw.githubusercontent.com/THZoria/prod.keys/main/prod.keys",
                            "https://raw.githubusercontent.com/AntiCryptoGPU/prod.keys/main/prod.keys",
                            "https://prodkeys.netlify.app/prod.keys",
                        })
                        {
                            try
                            {
                                var resp = await client.GetAsync(source);
                                if (!resp.IsSuccessStatusCode) continue;
                                var keys = await resp.Content.ReadAsStringAsync();
                                if (string.IsNullOrWhiteSpace(keys) || keys.Length < 100) continue;
                                File.WriteAllText(keysPath, keys);
                                System.Diagnostics.Debug.WriteLine("[AppServices] Ryujinx prod.keys téléchargées avec succès");
                                return;
                            }
                            catch { }
                        }
                        System.Diagnostics.Debug.WriteLine("[AppServices] Ryujinx prod.keys introuvables en ligne — les jeux commerciaux peuvent refuser de démarrer");
                    }
                    catch { }
                });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppServices] InitRyujinx error: {ex.Message}");
        }
    }

    /// <summary>Initialise Lime3DS pour les jeux 3DS si l'emulateur est installe.</summary>
    public static void InitLime3DS()
    {
        try
        {
            var emuDir = Path.Combine(Ui.StorageRoot, "Emulators", "Lime3DS");
            var limeExe = Path.Combine(emuDir, "lime.exe");
            if (!File.Exists(limeExe))
            {
                // Chercher dans les sous-dossiers
                var found = Directory.GetFiles(emuDir, "lime*.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (found != null) emuDir = Path.GetDirectoryName(found)!;
                else return; // Lime3DS pas installe
            }

            Lime3DSInstance = new Lime3DSHost(emuDir);
            System.Diagnostics.Debug.WriteLine($"[AppServices] Lime3DS services initialised dans: {emuDir}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppServices] InitLime3DS error: {ex.Message}");
        }
    }

    public static MainWindow? Shell { get; set; }

    /// <summary>
    /// Intercepteur de retour (bouton B) : la vue active peut le définir pour
    /// gérer elle-même le retour (fermer un sous-menu, un sélecteur, une modale…)
    /// au lieu de la navigation globale. Retourne true si le retour est géré.
    /// </summary>
    public static Func<bool>? BackInterceptor { get; set; }

    public static event Action? OnMetadataUpdated;

    public static void NotifyMetadataUpdated()
    {
        if (System.Windows.Application.Current?.Dispatcher != null)
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() => OnMetadataUpdated?.Invoke());
        else
            OnMetadataUpdated?.Invoke();
    }

    /// <summary>Initialisation rapide (BDD, dossiers) — appelée sur le thread UI.</summary>
    public static void InitializeCore()
    {
        var db = GameRepository.CreateContext();
        Repository = new GameRepository(db);
        Repository.EnsureSeed();
        
        // Initialisation des services de téléchargement
        var httpClient = new HttpClient();
        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        
        DownloadManager = new DownloadManager(httpClient, loggerFactory.CreateLogger<DownloadManager>());
        WiiUTitleKeyService = new TitleKeyService(httpClient, loggerFactory.CreateLogger<TitleKeyService>());
        SwitchTinfoilParser = new TinfoilParser(httpClient, loggerFactory.CreateLogger<TinfoilParser>());
        Metadata = new GameMetadataService();

        // Dossiers ROMs + Saves
        try
        {
            Directory.CreateDirectory(AppServices.Ui.StorageRoot);
            var romsDir = Path.Combine(AppServices.Ui.StorageRoot, "ROMs");
            Directory.CreateDirectory(romsDir);
            Directory.CreateDirectory(Path.Combine(AppServices.Ui.StorageRoot, "Saves"));
            Directory.CreateDirectory(Path.Combine(AppServices.Ui.StorageRoot, "Downloads"));
            
            // Cree tous les dossiers plateformes (3DS, Wii U, Switch, NES, SNES, etc.)
            var scanner = new AniGames.Emulators.RomScanner(romsDir);
            scanner.EnsurePlatformFolders();
        }
        catch { }

        // Init services CEMU si installe
        InitCemuServices();

        // Init BizHawk pour les consoles retro
        InitBizHawk();

        // Init Lime3DS pour les jeux 3DS si installe
        InitLime3DS();

        // Préchargement forcé des assemblies Ryujinx/SDL2/OpenTK : le cœur
        // embarqué y accède par nom dès le premier boot ; ce chargement
        // explicite depuis le dossier de l'app garantit que les copies
        // livrées sont utilisées (le graphe de deps.json est incomplet pour
        // ces références HintPath, la résolution par nom échouerait sinon).
        StaticPreloadEmulatorRuntime();

        // Init Ryujinx embarqué (Switch) — aucun émulateur externe requis
        InitRyujinx();
    }

    /// <summary>
    /// Charge par fichier tous les assemblies du runtime d'émulation présents
    /// dans le dossier de l'application, puis journalise l'issue. Le cache de
    /// l'ALC par défaut satisfait ensuite chaque demande par nom, même pour
    /// les assemblies absents du graphe de deps.json.
    /// </summary>
    private static void StaticPreloadEmulatorRuntime()
    {
        string[] prefixes = ["Ryujinx.", "SDL2", "OpenTK."];
        try
        {
            string baseDir = AppContext.BaseDirectory;
            foreach (var file in Directory.GetFiles(baseDir, "*.dll"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                bool relevant = prefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                if (!relevant) continue;

                try
                {
                    var loaded = System.Reflection.Assembly.LoadFrom(file);
                    System.Diagnostics.Debug.WriteLine($"[Preload] OK {name}: {loaded.FullName}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Preload] SKIP {name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Preload] ECHEC global: {ex.Message}");
        }
    }

    /// <summary>Scan des ROMs + fetch métadonnées — appelée sur thread d'arrière-plan.</summary>
    public static void InitializeMetadata()
    {
        try
        {
            var romsDir = Path.Combine(AppServices.Ui.StorageRoot, "ROMs");
            var scanner = new AniGames.Emulators.RomScanner(romsDir);
            
            System.Diagnostics.Debug.WriteLine($"[SCAN] Démarrage scan dans: {romsDir}");
            var scanned = scanner.ScanAll();
            System.Diagnostics.Debug.WriteLine($"[SCAN] {scanned.Count} ROM(s) détectée(s)");

            var metadataService = new GameMetadataService();

            foreach (var rom in scanned)
            {
                System.Diagnostics.Debug.WriteLine($"[SCAN] ROM trouvée: {rom.GameTitle} ({rom.Platform}) - {rom.FilePath}");
                
                var existing = Repository.GetAllGames()
                    .FirstOrDefault(g => g.Title.Equals(rom.GameTitle, StringComparison.OrdinalIgnoreCase) 
                                      && g.Platform == rom.Platform);

                if (existing == null)
                {
                    var coverColor = AniGames.Core.Models.PlatformCatalog.GetBadgeColor(rom.Platform);
                    
                    var metadata = metadataService.SearchGameAsync(rom.GameTitle, rom.Platform).GetAwaiter().GetResult();
                    
                    var game = new AniGames.Core.Models.Game
                    {
                        Title = metadata?.Name ?? rom.GameTitle,
                        Platform = rom.Platform,
                        RomPath = rom.FilePath,
                        IsInstalled = true,
                        InLibrary = true,
                        Genre = metadata?.Genres.FirstOrDefault() ?? "Inconnu",
                        Description = !string.IsNullOrEmpty(metadata?.Description) ? metadata.Description : string.Empty,
                        CoverColor = coverColor,
                        CoverUrl = metadata?.BackgroundImage,
                        BackgroundUrl = metadata?.BackgroundImage,
                        Rating = metadata?.Rating ?? 0,
                        ReleaseYear = metadata?.ReleaseDate?.Year ?? 0
                    };
                    Repository.AddGame(game);
                    System.Diagnostics.Debug.WriteLine($"[SCAN] Jeu ajouté: {game.Title}, Cover: {game.CoverUrl ?? "NULL"}");
                }
                else
                {
                    existing.RomPath = rom.FilePath;
                    existing.IsInstalled = true;
                    existing.InLibrary = true;
                    if (string.IsNullOrEmpty(existing.CoverColor))
                    {
                        existing.CoverColor = AniGames.Core.Models.PlatformCatalog.GetBadgeColor(rom.Platform);
                    }
                    
                    if (string.IsNullOrEmpty(existing.CoverUrl))
                    {
                        var metadata = metadataService.SearchGameAsync(existing.Title, existing.Platform).GetAwaiter().GetResult();
                        if (metadata?.BackgroundImage != null)
                        {
                            existing.CoverUrl = metadata.BackgroundImage;
                            existing.BackgroundUrl = metadata.BackgroundImage;
                            existing.Description = metadata.Description ?? existing.Description;
                            existing.Genre = metadata.Genres.FirstOrDefault() ?? existing.Genre;
                            existing.Rating = metadata.Rating;
                        }
                    }
                    
                    Repository.UpdateGame(existing);
                    System.Diagnostics.Debug.WriteLine($"[SCAN] Jeu mis à jour: {existing.Title}, Cover: {existing.CoverUrl ?? "NULL"}");
                }
                
                Thread.Sleep(50);
            }

            NotifyMetadataUpdated();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[SCAN] ERREUR: {ex}");
        }
    }
}