using System.Diagnostics;
using System.IO;
using System.Windows;
using AniGames.Core.Models;
using AniGames.Emulators;

namespace AniGames.App.Services;

/// <summary>État réel d'un lancement de jeu en cours.</summary>
public enum LaunchPhase
{
    /// <summary>Aucun lancement en cours.</summary>
    None,
    /// <summary>L'émulateur est en cours de démarrage.</summary>
    InProgress,
    /// <summary>Le processus émulateur a réellement démarré.</summary>
    Ready,
    /// <summary>Le lancement a échoué (message déjà affiché).</summary>
    Failed,
}

/// <summary>
/// Orchestre la navigation entre sections, la page de détail d'un jeu et les
/// overlays globaux (centre rapide, overlay de jeu, modales).
/// </summary>
public sealed class NavigationService
{
    private readonly Stack<object> _backStack = new();
    private AniGames.Emulators.RealEmulatorManager? _emuManager;
    private CemuHost? _cemuHost;
    private CemuEmbedWindow? _cemuEmbedWindow;
    private Lime3DSHost? _lime3DSHost;
    private Lime3DSEmbedWindow? _lime3DSWindow;
    private BizHawkHost? _bizHawkHost;
    private BizHawkGameWindow? _bizHawkWindow;
    private SwitchGameWindow? _switchWindow;

    public AppSection Section { get; private set; } = AppSection.Accueil;
    public Game? SelectedGame { get; private set; }
    public bool IsGameDetailOpen => SelectedGame != null;
    public bool IsQuickSettingsOpen { get; private set; }

    public Game? RunningGame { get; private set; }
    public bool IsOverlayOpen { get; private set; }

    public bool IsLaunching { get; private set; }
    public Game? LaunchingGame { get; private set; }

    /// <summary>État réel du lancement courant (pilote l'écran de chargement).</summary>
    public LaunchPhase LaunchState { get; private set; } = LaunchPhase.None;

    public event EventHandler? Changed;

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    public void Navigate(AppSection section)
    {
        _backStack.Clear();
        Section = section;
        SelectedGame = null;
        Raise();
    }

    /// <summary>Ouvre la page détail d'un jeu (empilé sur la section courante).</summary>
    public void OpenGame(Game game)
    {
        _backStack.Push(game);
        SelectedGame = game;
        Raise();
    }

    /// <summary>Ouvre la page détail d'un jeu depuis le shop.</summary>
    public void NavigateToGameDetail(Game game)
    {
        _backStack.Clear();
        Section = AppSection.Shop; // Reste dans le shop
        SelectedGame = game;
        Raise();
    }

    public void Back()
    {
        if (IsOverlayOpen) { CloseOverlay(); return; }
        if (IsQuickSettingsOpen) { ToggleQuickSettings(false); return; }

        if (SelectedGame != null)
        {
            // NavigateToGameDetail vide la pile sans empiler : Pop seulement si non vide.
            if (_backStack.Count > 0)
                _backStack.Pop();
            SelectedGame = null;
            Raise();
            return;
        }

        // Façon console : B ramène toujours à l'accueil depuis une section.
        if (Section != AppSection.Accueil)
        {
            Navigate(AppSection.Accueil);
        }
    }

    public void ToggleQuickSettings(bool? open = null)
    {
        IsQuickSettingsOpen = open ?? !IsQuickSettingsOpen;
        Raise();
    }

    public void LaunchGame(Game game)
    {
        try
        {
            if (game == null)
            {
                ToastService.Instance.Show("Erreur: Jeu introuvable", ToastKind.Error);
                return;
            }

            // Anti-double-déclenchement (A manette + clic, double activation) :
            // un lancement déjà en cours ignore toute nouvelle demande.
            if (IsLaunching)
                return;

            // Validation AVANT d'afficher l'écran de chargement : aucun faux départ.
            if (string.IsNullOrEmpty(game.RomPath))
            {
                ToastService.Instance.Show($"Aucun fichier ROM associé à {game.Title}", ToastKind.Warning);
                return;
            }
            if (!File.Exists(game.RomPath) && !Directory.Exists(game.RomPath))
            {
                ToastService.Instance.Show($"Fichier/dossier ROM introuvable\n{game.RomPath}", ToastKind.Warning);
                return;
            }

            IsLaunching = true;
            LaunchingGame = game;
            LaunchState = LaunchPhase.InProgress;
            Raise();

            // Lancer l'émulateur en arrière-plan (caché) pendant que le loading tourne
            Task.Run(() =>
            {
                try
                {
                    // Wii U: utiliser CemuEmbedWindow pour l'integration fenetre
                    if (game.Platform == GamePlatform.WiiU)
                    {
                        // Initialiser CemuHost si pas deja fait (ex: CEMU installe apres le start)
                        if (AppServices.CemuHostInstance == null)
                        {
                            AppServices.InitCemuServices();
                        }

                        if (AppServices.CemuHostInstance != null)
                        {
                            _cemuHost = AppServices.CemuHostInstance;

                            Application.Current.Dispatcher.Invoke(() =>
                            {
                                game.LastPlayed = DateTime.Now;
                                game.Sessions++;
                                AppServices.Repository.UpdateGame(game);
                                LaunchState = LaunchPhase.Ready;
                                Raise();

                                // Cacher la fenetre principale pendant le jeu
                                AppServices.Shell?.Hide();

                                // Creer et montrer la fenetre de lancement
                                var embedWin = new CemuEmbedWindow();
                                _cemuEmbedWindow = embedWin;
                                embedWin.Closed += (_, _) =>
                                {
                                    _cemuEmbedWindow = null;
                                    // Restaurer la fenetre principale
                                    AppServices.Shell?.Show();
                                    AppServices.Shell?.Activate();
                                    if (RunningGame != null) StopGame();
                                };
                                embedWin.Show();

                                // Lancer CEMU en plein ecran
                                _ = embedWin.LaunchAndEmbedAsync(_cemuHost, game.RomPath, AppServices.CemuConfig);
                            });
                            return;
                        }
                    }

                    // 3DS: utiliser Lime3DS avec embedding fenetre
                    if (game.Platform == GamePlatform.ThreeDS)
                    {
                        // Initialiser Lime3DS si pas deja fait (ex: installe apres le start)
                        if (AppServices.Lime3DSInstance == null)
                        {
                            AppServices.InitLime3DS();
                        }

                        if (AppServices.Lime3DSInstance != null)
                        {
                            _lime3DSHost = AppServices.Lime3DSInstance;

                            Application.Current.Dispatcher.Invoke(() =>
                            {
                                game.LastPlayed = DateTime.Now;
                                game.Sessions++;
                                AppServices.Repository.UpdateGame(game);
                                LaunchState = LaunchPhase.Ready;
                                Raise();

                                // Cacher la fenetre principale pendant le jeu
                                AppServices.Shell?.Hide();

                                // Creer et montrer la fenetre d'embedding Lime3DS
                                var limeWin = new Lime3DSEmbedWindow();
                                _lime3DSWindow = limeWin;
                                limeWin.Closed += (_, _) =>
                                {
                                    _lime3DSWindow = null;
                                    // Restaurer la fenetre principale
                                    AppServices.Shell?.Show();
                                    AppServices.Shell?.Activate();
                                    if (RunningGame != null) StopGame();
                                };
                                limeWin.Show();

                                // Lancer Lime3DS en mode embed
                                _ = limeWin.LaunchAndEmbedAsync(_lime3DSHost, game.RomPath);
                            });
                            return;
                        }
                    }

                    // Switch: coeur Ryujinx headless embarque (AniGames.SwitchLauncher.exe)
                    // lance en processus enfant - aucun emulateur externe a installer.
                    if (game.Platform == GamePlatform.Switch)
                    {
                        Application.Current.Dispatcher.Invoke(async () =>
                        {
                            game.LastPlayed = DateTime.Now;
                            game.Sessions++;
                            AppServices.Repository.UpdateGame(game);
                            LaunchState = LaunchPhase.Ready;
                            Raise();

                            // Cacher la fenetre principale pendant le jeu
                            AppServices.Shell?.Hide();

                            // Lancer le jeu dans une fenetre AniGames plein ecran :
                            // la fenetre du moteur est epinglee dedans (pas de popup).
                            var switchWin = new SwitchGameWindow();
                            _switchWindow = switchWin;
                            switchWin.Closed += (_, _) =>
                            {
                                _switchWindow = null;
                                // Restaurer la fenetre principale
                                AppServices.Shell?.Show();
                                AppServices.Shell?.Activate();
                                if (RunningGame != null) StopGame();
                            };
                            switchWin.Show();

                            bool ok = await switchWin.LaunchAsync(game.RomPath);
                            if (!ok)
                            {
                                switchWin.Close();
                                FailLaunch(game, $"Impossible de lancer {game.Title}\nLe moteur Switch n'a pas pu démarrer.");
                            }
                        });
                        return;
                    }

                    // Consoles retro: utiliser BizHawk (integrate C# pur)
                    if (IsBizHawkPlatform(game.Platform, game.RomPath))
                    {
                        // Instance FRAÎCHE à chaque lancement : la fenêtre de jeu
                        // dispose son hôte à la fermeture, l'instance partagée du
                        // boot ne doit jamais être réutilisée (échecs aléatoires).
                        var firmwareDir = Path.Combine(AppServices.Ui.StorageRoot, "Firmware");
                        var saveRamDir = Path.Combine(AppServices.Ui.StorageRoot, "Saves", "BizHawk");
                        var bizHost = new BizHawkHost(firmwareDir, saveRamDir);
                        _bizHawkHost = bizHost;

                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            game.LastPlayed = DateTime.Now;
                            game.Sessions++;
                            AppServices.Repository.UpdateGame(game);
                            LaunchState = LaunchPhase.Ready;
                            Raise();

                            // Cacher la fenetre principale pendant le jeu
                            AppServices.Shell?.Hide();

                            // Creer et montrer la fenetre BizHawk
                            var bizWin = new BizHawkGameWindow();
                            _bizHawkWindow = bizWin;
                            bizWin.Closed += (_, _) =>
                            {
                                _bizHawkWindow = null;
                                // Restaurer la fenetre principale
                                AppServices.Shell?.Show();
                                AppServices.Shell?.Activate();
                                if (RunningGame != null) StopGame();
                            };
                            bizWin.Show();

                            // Lancer le jeu BizHawk
                            _ = bizWin.LaunchAsync(bizHost, game.RomPath);
                        });
                        return;
                    }

                    // Autres plateformes: utiliser RealEmulatorManager
                    var emulatorsDir = Path.Combine(AppServices.Ui.StorageRoot, "Emulators");
                    var emuManager = new AniGames.Emulators.RealEmulatorManager(emulatorsDir);

                    if (!emuManager.LaunchGameBackground(game, game.RomPath))
                    {
                        FailLaunch(game, $"Impossible de lancer {game.Title}\nVérifiez que l'émulateur est installé.");
                        return;
                    }

                    _emuManager = emuManager;

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        game.LastPlayed = DateTime.Now;
                        game.Sessions++;
                        AppServices.Repository.UpdateGame(game);

                        LaunchState = LaunchPhase.Ready;
                        Raise();
                    });

                    // Surveiller le VRAI processus lancé : à sa fermeture, retour à l'accueil.
                    var proc = emuManager.LaunchedProcess;
                    if (proc != null)
                    {
                        try
                        {
                            proc.EnableRaisingEvents = true;
                            proc.Exited += (sender, e) =>
                            {
                                Application.Current.Dispatcher.Invoke(() =>
                                {
                                    if (RunningGame != null)
                                        StopGame();
                                });
                            };
                        }
                        catch
                        {
                            // Impossible de surveiller le processus : non bloquant.
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogLaunchError(ex);
                    FailLaunch(game, $"Erreur lors du lancement\n{Describe(ex)}");
                }
            });
        }
        catch (Exception ex)
        {
            LogLaunchError(ex);
            ToastService.Instance.Show($"Erreur lors du lancement\n{Describe(ex)}", ToastKind.Error);
            IsLaunching = false;
            LaunchingGame = null;
            LaunchState = LaunchPhase.None;
            Raise();
        }
    }

    /// <summary>Message d'erreur complet, avec la cause interne la plus profonde.</summary>
    private static string Describe(Exception ex)
    {
        var e = ex;
        while (e.InnerException != null) e = e.InnerException;
        return e.Message;
    }

    /// <summary>Journalise la chaîne complète des exceptions de lancement.</summary>
    private static void LogLaunchError(Exception ex)
    {
        try
        {
            var sb = new System.Text.StringBuilder($"[{DateTime.Now:HH:mm:ss}] [LAUNCH ERROR] {ex}\r\n");
            for (var e = ex.InnerException; e != null; e = e.InnerException)
                sb.Append($"  └─ {e}\r\n");
            sb.Append("\r\n");
            File.AppendAllText(App.LogPath, sb.ToString());
        }
        catch { }
    }

    /// <summary>Échec de lancement : réinitialise l'état et ferme l'écran de chargement.</summary>
    private void FailLaunch(Game game, string message)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            LaunchState = LaunchPhase.Failed;
            IsLaunching = false;
            LaunchingGame = null;
            Raise();
            ToastService.Instance.Show(message, ToastKind.Warning);
        });
    }

    /// <summary>Appelé quand l'écran de chargement atteint 100% : n'entre en jeu que si le lancement a réussi.</summary>
    public void FinishLaunch(Game game)
    {
        if (LaunchState != LaunchPhase.Ready)
        {
            // Lancement échoué ou abandonné : ne surtout pas déclarer le jeu en cours.
            IsLaunching = false;
            LaunchingGame = null;
            LaunchState = LaunchPhase.None;
            Raise();
            return;
        }

        IsLaunching = false;
        LaunchingGame = null;
        LaunchState = LaunchPhase.None;
        CloseQuickSettings();
        RunningGame = game;
        IsOverlayOpen = true;
        Raise();

        // Mettre l'émulateur au premier plan (la référence est conservée pour StopGame).
        _emuManager?.BringToFront();
    }

    public void CloseOverlay()
    {
        IsOverlayOpen = false;
        Raise();
    }

    public void CloseQuickSettings()
    {
        if (!IsQuickSettingsOpen) return;
        IsQuickSettingsOpen = false;
        Raise();
    }

    public void StopGame()
    {
        RunningGame = null;
        IsOverlayOpen = false;
        IsLaunching = false;
        LaunchingGame = null;
        LaunchState = LaunchPhase.None;
        Section = AppSection.Accueil;
        SelectedGame = null;
        Raise();

        // Arrêter réellement l'émulateur lancé, le cas échéant.
        var mgr = _emuManager;
        _emuManager = null;
        mgr?.StopLaunched();

        // Arrêter CEMU si utilisé
        var cemu = _cemuHost;
        _cemuHost = null;
        cemu?.Stop();

        // Fermer la fenetre d'embedding CEMU si ouverte
        var embedWin = _cemuEmbedWindow;
        _cemuEmbedWindow = null;
        try { embedWin?.Close(); } catch { }

        // Arrêter Lime3DS si utilisé
        var lime3DS = _lime3DSHost;
        _lime3DSHost = null;
        lime3DS?.Stop();

        // Fermer la fenetre d'embedding Lime3DS si ouverte
        var limeWin = _lime3DSWindow;
        _lime3DSWindow = null;
        try { limeWin?.Close(); } catch { }

        // Arrêter BizHawk si utilisé
        var bizHawk = _bizHawkHost;
        _bizHawkHost = null;
        bizHawk?.StopEmulation();

        // Fermer la fenetre BizHawk si ouverte
        var bizWin = _bizHawkWindow;
        _bizHawkWindow = null;
        try { bizWin?.Close(); } catch { }

        // Arreter le moteur Switch (fenetre d'embedding) si ouverte
        var switchWin = _switchWindow;
        _switchWindow = null;
        try { switchWin?.StopAndClose(); } catch { }

        // Forcer le masquage du loading overlay
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            AppServices.Shell?.HideLaunchOverlayForced();
        });
    }

    /// <summary>État de veille global (écran de veille plein écran).</summary>
    public bool IsSleeping { get; private set; }

    public void Sleep()
    {
        IsSleeping = true;
        Raise();
    }

    public void Wake()
    {
        IsSleeping = false;
        Raise();
    }

    /// <summary>Verifie si la plateforme/ROM est supportee par BizHawk.</summary>
    private static bool IsBizHawkPlatform(GamePlatform platform, string romPath)
    {
        // Plateformes supportees par BizHawk
        if (platform == GamePlatform.N64) return true;
        if (platform == GamePlatform.NES) return true;
        if (platform == GamePlatform.SNES) return true;
        if (platform == GamePlatform.GB) return true;
        if (platform == GamePlatform.GBA) return true;
        if (platform == GamePlatform.Genesis) return true;
        if (platform == GamePlatform.PS1) return true;

        // Pour "Autre", verifier l'extension de fichier
        if (platform == GamePlatform.Autre)
        {
            var ext = Path.GetExtension(romPath).ToLowerInvariant();
            return ext switch
            {
                ".nes" or ".unf" => true,      // NES
                ".smc" or ".sfc" or ".swc" => true, // SNES
                ".gb" or ".gbc" => true,       // GB/GBC
                ".gba" => true,                // GBA
                ".gen" or ".md" or ".smd" => true, // Genesis
                ".pce" => true,                // PC Engine
                ".sms" or ".gg" => true,       // Master System / Game Gear
                ".a26" => true,                // Atari 2600
                ".a78" => true,                // Atari 7800
                ".col" => true,                // ColecoVision
                ".ws" or ".wsc" => true,       // WonderSwan
                ".ngp" or ".ngc" => true,      // Neo Geo Pocket
                _ => false
            };
        }

        return false;
    }
}
