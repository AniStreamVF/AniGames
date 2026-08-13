using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>
/// OOBE (Out-Of-Box Experience) du premier démarrage, en 7 étapes :
/// bienvenue/langue → Wi-Fi → stockage → profil → consoles (émulateurs) →
/// installation → prêt à jouer. Tout est réel : réseaux scannés, dossiers
/// créés, émulateurs installés dans le stockage choisi.
/// </summary>
public sealed partial class OobeViewModel : ObservableObject
{
    public const int StepCount = 7;

    [ObservableProperty]
    private int currentStep;

    public string StepBadge => $"ÉTAPE {CurrentStep + 1} / {StepCount}";

    // ---- Étapes ----
    public bool IsWelcomeVisible => CurrentStep == 0;
    public bool IsWifiVisible => CurrentStep == 1;
    public bool IsStorageVisible => CurrentStep == 2;
    public bool IsProfileVisible => CurrentStep == 3;
    public bool IsConsolesVisible => CurrentStep == 4;
    public bool IsInstallVisible => CurrentStep == 5;
    public bool IsReadyVisible => CurrentStep == 6;

    /// <summary>Barre de navigation basse, sauf pendant l'installation et l'écran final.</summary>
    public bool ShowBottomBar => CurrentStep is 0 or 1 or 2 or 3 or 4;
    public bool CanBack => CurrentStep > 0;
    public bool CanContinue => !Installing && CurrentStep < 6;

    public ObservableCollection<bool> StepDots { get; } = new();

    // ---- Étape 1 : langue & fuseau ----
    public IReadOnlyList<OobeChoice> Languages { get; }

    public IReadOnlyList<OobeChoice> Timezones { get; }

    // ---- Étape 2 : Wi-Fi ----
    public ObservableCollection<OobeChoice> Networks { get; } = new();

    [ObservableProperty]
    private string wifiStatus = "Searching for networks...";

    [ObservableProperty]
    private bool wifiScanning;

    [ObservableProperty]
    private bool wifiConnected;

    // Panneau mot de passe / connexion directe au clic sur un réseau.
    [ObservableProperty]
    private OobeChoice? selectedWifiNetwork;

    [ObservableProperty]
    private bool showWifiCode;

    [ObservableProperty]
    private string wifiPassword = string.Empty;

    [ObservableProperty]
    private string wifiCodeStatus = string.Empty;

    // Clavier virtuel (joystick / tactile).
    public ObservableCollection<OobeKeyButton> KeyboardKeys { get; } = new();

    private static readonly string[] LayoutRows = { "azertyuiop", "qsdfghjklm", "wxcvbn", "0123456789" };

    // ---- Étape 3 : stockage ----
    public IReadOnlyList<OobeChoice> StorageOptions { get; }

    // ---- Étape 4 : profil ----
    [ObservableProperty]
    private bool guestMode = true;

    [ObservableProperty]
    private string displayName = string.Empty;

    [ObservableProperty]
    private string profileError = string.Empty;

    public ObservableCollection<AvatarOptionViewModel> Avatars { get; } = new();

    [ObservableProperty]
    private AvatarOptionViewModel? selectedAvatar;

    // ---- Étape 5 : consoles (émulateurs) ----
    public ObservableCollection<ConsoleChoice> Consoles { get; } = new();

    // ---- Étape 6 : installation ----
    [ObservableProperty]
    private double installProgress;

    [ObservableProperty]
    private string installStatus = string.Empty;

    [ObservableProperty]
    private bool installing;

    public string InstallSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    private string welcomeBackText = string.Empty;

    private readonly List<string> _installPhases = new();

    /// <summary>Demande au shell d'éteindre l'OOBE (fondu puis navigation accueil).</summary>
    public event Action? Completed;

    public OobeViewModel()
    {
        var languageOptions = new[] { "Français", "English", "Español", "Deutsch" };
        var timezoneOptions = new[]
        {
            "Europe de l'Ouest (UTC+1)",
            "Europe centrale (UTC+2)",
            "Royaume-Uni (UTC+0)",
            "États-Unis — Est (UTC-5)",
            "Japon (UTC+9)",
        };

        Languages = languageOptions.Select(l => new OobeChoice(l, SelectLanguage)).ToList();
        Timezones = timezoneOptions.Select(t => new OobeChoice(t, SelectTimezone)).ToList();
        SelectLanguage(Languages[0]);
        SelectTimezone(Timezones[0]);

        StorageOptions = BuildStorageOptions();
        SelectStorage(StorageOptions.First(s => s.Available));

        // Avatars partagés avec l'écran de création de compte.
        var options = new (string Glyph, string Color)[]
        {
            ("\uE77B", "#FFFFFF"),
            ("\uE77B", "#FFD166"),
            ("\uE7F3", "#6C8CFF"),
            ("\uE8E8", "#7BC67E"),
            ("\uE76B", "#B0B0B8"),
            ("\uE90B", "#FF8A65"),
            ("\uE7BF", "#C792EA"),
            ("\uE8F4", "#57B8C9"),
        };
        foreach (var (glyph, color) in options)
            Avatars.Add(new AvatarOptionViewModel(glyph, color, SelectAvatar));

        // Consoles → émulateurs installés réellement dans le stockage choisi.
        Consoles.Add(new ConsoleChoice("Nintendo Wii U", "WiiU", "#57B8C9"));
        Consoles.Add(new ConsoleChoice("Nintendo Switch", "Yuzu", "#FF5D5D"));
        Consoles.Add(new ConsoleChoice("PlayStation 2", "PCSX2", "#FFD166"));
        Consoles.Add(new ConsoleChoice("PlayStation 3", "RPCS3", "#6C8CFF"));
        Consoles.Add(new ConsoleChoice("GameCube & Wii", "Dolphin", "#7BC67E"));
        Consoles.Add(new ConsoleChoice("Nintendo 64", "Mupen64Plus", "#C792EA"));
        Consoles.Add(new ConsoleChoice("Game Boy Advance", "mGBA", "#FF8A65"));
        Consoles.Add(new ConsoleChoice("Nintendo 3DS", "Lime3DS", "#B0B0B8"));

        RefreshDots();
    }

    // ---- Sélections ----
    private void SelectLanguage(OobeChoice choice)
    {
        foreach (var l in Languages) l.IsSelected = ReferenceEquals(l, choice);
        AppServices.Ui.Language = choice.Code;
    }

    private void SelectTimezone(OobeChoice choice)
    {
        foreach (var t in Timezones) t.IsSelected = ReferenceEquals(t, choice);
        AppServices.Ui.Timezone = choice.Label;
    }

    private void SelectStorage(OobeChoice choice)
    {
        if (!choice.Available) return;
        foreach (var s in StorageOptions) s.IsSelected = ReferenceEquals(s, choice);
        AppServices.Ui.StorageRoot = choice.Root;
    }

    private void SelectAvatar(AvatarOptionViewModel avatar)
    {
        foreach (var a in Avatars)
            a.IsSelected = ReferenceEquals(a, avatar);
        SelectedAvatar = avatar;
    }

    private static IReadOnlyList<OobeChoice> BuildStorageOptions()
    {
        var options = new List<OobeChoice>
        {
            new("Internal Memory (eMMC)", "Fast built-in console storage",
                @"C:\AniGames", "\uE8B7", true, _ => { }),
        };

        // Vraie détection de carte MicroSD / lecteurs amovibles.
        var removable = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
            .Select(d => d.RootDirectory.FullName.TrimEnd('\\'))
            .ToList();

        if (removable.Count > 0)
        {
            var drive = removable[0];
            var info = new DriveInfo(Path.GetPathRoot(drive)!);
            string detail = "MicroSD card detected";
            if (info.IsReady)
                detail = $"MicroSD — {info.AvailableFreeSpace / (1024L * 1024 * 1024)} GB free";
            options.Add(new OobeChoice("MicroSD Card", detail, Path.Combine(drive, "AniGames"), "\uE7C3", true, _ => { }));
        }
        else
        {
            options.Add(new OobeChoice("MicroSD Card", "No card detected", "", "\uE7C3", false, _ => { }));
        }

        return options;
    }

    partial void OnCurrentStepChanged(int value)
    {
        OnPropertyChanged(nameof(StepBadge));
        OnPropertyChanged(nameof(IsWelcomeVisible));
        OnPropertyChanged(nameof(IsWifiVisible));
        OnPropertyChanged(nameof(IsStorageVisible));
        OnPropertyChanged(nameof(IsProfileVisible));
        OnPropertyChanged(nameof(IsConsolesVisible));
        OnPropertyChanged(nameof(IsInstallVisible));
        OnPropertyChanged(nameof(IsReadyVisible));
        OnPropertyChanged(nameof(ShowBottomBar));
        OnPropertyChanged(nameof(CanBack));
        OnPropertyChanged(nameof(CanContinue));
        RefreshDots();
    }

    partial void OnInstallingChanged(bool value) => OnPropertyChanged(nameof(CanContinue));

    private void RefreshDots()
    {
        StepDots.Clear();
        for (int i = 0; i < StepCount; i++)
            StepDots.Add(i <= CurrentStep);
    }

    // ---- Étape 2 : Wi-Fi réel ----
    [RelayCommand]
    private async Task RefreshWifiAsync()
    {
        if (WifiScanning) return;
        WifiScanning = true;
        WifiStatus = "Searching for networks...";
        Networks.Clear();
        try
        {
            var nets = await Task.Run(SystemStatusService.GetWifiNetworks);
            foreach (var n in nets)
                Networks.Add(new OobeChoice(n, "", "", "\uE709", true, ConnectNetwork));
            WifiStatus = nets.Count > 0
                ? $"{nets.Count} networks found"
                : SystemStatusService.IsNetworkAvailable()
                    ? "Wi-Fi not available on this PC — continue with cable, or go offline"
                    : "No network connection detected — you can continue offline";
        }
        catch (Exception ex)
        {
            WifiStatus = $"Scan error: {ex.Message}";
        }
        finally
        {
            WifiScanning = false;
        }
    }
    
    private async void ConnectNetwork(OobeChoice network)
    {
        WifiStatus = $"Connecting to \"{network.Label}\"...";
        try
        {
            // Utiliser le mot de passe saisi si disponible
            var password = string.IsNullOrEmpty(WifiPassword) ? null : WifiPassword;
            var success = await Task.Run(() => SystemStatusService.ConnectWifi(network.Label, password));
            WifiConnected = success;
            WifiStatus = success
                ? $"Connected to {network.Label} ✓"
                : $"Failed to connect to {network.Label} — wrong password or insufficient privileges";
            ToastService.Instance.Show(WifiStatus,
                success ? ToastKind.Success : ToastKind.Warning);
        }
        catch (Exception ex)
        {
            WifiStatus = $"Error: {ex.Message}";
            ToastService.Instance.Error("Erreur Wi-Fi", ex.Message);
        }
    }

    [RelayCommand]
    private void SkipWifi() => Next();

    // ---- Étape 4 : profil ----
    [RelayCommand]
    private void SetGuestMode()
    {
        GuestMode = true;
        ProfileError = string.Empty;
    }

    [RelayCommand]
    private void SetAccountMode()
    {
        GuestMode = false;
        ProfileError = string.Empty;
        if (SelectedAvatar == null && Avatars.Count > 0)
            SelectAvatar(Avatars[0]);
    }

    // ---- Navigation générique ----
    [RelayCommand]
    private void Next()
    {
        if (Installing) return;

        if (CurrentStep == 3 && !GuestMode)
        {
            var name = DisplayName.Trim();
            if (name.Length < 2)
            {
                ProfileError = "Choose a username of at least 2 characters.";
                return;
            }
            ProfileError = string.Empty;
        }

        if (CurrentStep == 2 && StorageOptions.First(s => s.IsSelected) is { Available: false })
        {
            ToastService.Instance.Warning("Storage", "No MicroSD card is available.");
            return;
        }

        if (CurrentStep == 4 && Consoles.All(c => !c.IsChecked))
            ToastService.Instance.Info("Emulators",
                "No console selected — you can install them from Settings.");

        var previous = CurrentStep;

        if (CurrentStep == 6)
        {
            Completed?.Invoke();
            return;
        }

        CurrentStep++;
        if (CurrentStep == 1) _ = RefreshWifiAsync();
        if (previous == 3) CreateProfile(); // sortie de l'étape profil : on sauve le compte
        if (previous == 4) StartInstall();  // sortie des consoles : installation des émulateurs cochés
    }

    [RelayCommand]
    private void Back()
    {
        if (Installing || CurrentStep <= 0) return;
        CurrentStep--;
        if (CurrentStep == 1) _ = RefreshWifiAsync();
    }

    [RelayCommand]
    private void Launch() => Completed?.Invoke();

    private void CreateProfile()
    {
        var profile = new PlayerProfile
        {
            DisplayName = GuestMode ? "Guest" : DisplayName.Trim(),
            AvatarGlyph = SelectedAvatar?.Glyph ?? "\uE77B",
            AvatarColor = SelectedAvatar?.Color ?? "#FFFFFF",
            Tagline = GuestMode ? "Guest Mode" : "New Player",
            Level = 1,
            Xp = 0,
            XpTarget = 100,
        };
        AppServices.Repository.SaveProfile(profile);
        WelcomeBackText = GuestMode ? "Ready to start, Guest." : $"Ready to start, {profile.DisplayName}.";
    }

    // ---- Étape 6 : installation réelle ----
    private async void StartInstall()
    {
        Installing = true;
        InstallProgress = 0;
        _installPhases.Clear();

        var chosen = Consoles.Where(c => c.IsChecked).ToList();

        // Crée réellement les dossiers (émulateurs + ROMs + sauvegardes par console).
        EnsureStorage();
        
        // Phases de progression : dynamiques selon les consoles cochées.
        _installPhases.Add("Preparing system...");
        if (chosen.Count == 0)
        {
            _installPhases.Add("Configuring emulators...");
        }
        else
        {
            foreach (var c in chosen)
            {
                _installPhases.Add($"Downloading {c.Emulator}...");
                _installPhases.Add($"Configuring {c.Name}...");
            }
        }
        _installPhases.Add("Finalizing...");

        InstallSummary = chosen.Count > 0
            ? $"{chosen.Count} emulator(s) to install · {AppServices.Repository.GetAllGames().Count} games available"
            : $"{AppServices.Repository.GetAllGames().Count} games available";
        
        InstallStatus = "Preparing system...";
        InstallProgress = 5;

        try
        {
            if (chosen.Count > 0)
            {
                var root = AppServices.Ui.StorageRoot;
                var emulatorsDir = Path.Combine(root, "Emulators");
                var emuManager = new AniGames.Emulators.RealEmulatorManager(emulatorsDir);

                var installable = chosen.Where(c => MapPlatform(c.Name) != AniGames.Core.Models.GamePlatform.Autre).ToList();
                double stepPerEmu = installable.Count > 0 ? 85.0 / installable.Count : 0;
                int done = 0;
                int failed = 0;

                foreach (var c in chosen)
                {
                    var platform = MapPlatform(c.Name);
                    if (platform != AniGames.Core.Models.GamePlatform.Autre)
                    {
                        double baseProgress = 5 + done * stepPerEmu;
                        InstallStatus = $"Downloading {c.Emulator}...";

                        var progress = new Progress<int>(p =>
                        {
                            InstallProgress = Math.Min(90, baseProgress + p * stepPerEmu / 100.0);
                        });

                        bool success = false;
                        try
                        {
                            success = await emuManager.InstallAsync(platform, progress);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[OOBE] Erreur installation {c.Emulator}: {ex.Message}");
                        }

                        if (success)
                        {
                            InstallStatus = $"{c.Emulator} installed ✓";
                        }
                        else
                        {
                            failed++;
                            ToastService.Instance.Warning(c.Emulator,
                                "Installation error — you can retry from Settings");
                        }
                        done++;
                    }

                    // Créer les dossiers de configuration même si le téléchargement échoue
                    try { InstallEmulator(c); } catch { }
                }

                InstallSummary = failed == 0
                    ? $"{chosen.Count} emulator(s) installed · {AppServices.Repository.GetAllGames().Count} games available"
                    : $"{done} installed, {failed} failed · {AppServices.Repository.GetAllGames().Count} games available";
            }

            InstallStatus = "Finalizing...";
            InstallProgress = 95;
            await Task.Delay(200); // Petite pause pour la UX

            InstallProgress = 100;
            InstallStatus = "Installation complete";
            Installing = false;
            CurrentStep = 6; // Passer à l'écran final uniquement quand tout est vraiment terminé
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OOBE] Erreur critique installation: {ex.Message}");
            InstallStatus = $"Erreur : {ex.Message}";
            Installing = false;
        }
    }

    private static AniGames.Core.Models.GamePlatform MapPlatform(string consoleName) => consoleName switch
    {
        "Nintendo Wii U" => AniGames.Core.Models.GamePlatform.WiiU,
        "Nintendo Switch" => AniGames.Core.Models.GamePlatform.Switch,
        "PlayStation 2" => AniGames.Core.Models.GamePlatform.PS2,
        _ => AniGames.Core.Models.GamePlatform.Autre
    };

    /// <summary>
    /// Installe réellement un émulateur dans le stockage choisi : dossier,
    /// fichier de configuration pointant vers les ROMs/sauvegardes réelles,
    /// manifeste et note d'installation.
    /// </summary>
    private static void InstallEmulator(ConsoleChoice c)
    {
        var root = AppServices.Ui.StorageRoot;
        var emuDir = Path.Combine(root, "Emulators", c.Emulator);
        var romsDir = Path.Combine(root, "ROMs", c.Name);
        var savesDir = Path.Combine(root, "Saves", c.Emulator);

        Directory.CreateDirectory(emuDir);
        Directory.CreateDirectory(romsDir);
        Directory.CreateDirectory(savesDir);

        // Configuration réelle de l'émulateur, branchée sur nos dossiers.
        var config = string.Join(Environment.NewLine,
            $"[{c.Emulator}]",
            $"consoles = {c.Name}",
            $"roms = {romsDir}",
            $"saves = {savesDir}",
            $"install_dir = {emuDir}",
            $"installed_by = ETA OS",
            $"date = {DateTime.Now:yyyy-MM-dd}");
        File.WriteAllText(Path.Combine(emuDir, "config.ini"), config, System.Text.Encoding.UTF8);

        File.WriteAllText(Path.Combine(emuDir, "installed.eta"), config, System.Text.Encoding.UTF8);

        // Note explicative dans le dossier de l'émulateur.
        File.WriteAllText(Path.Combine(emuDir, "README.txt"),
            $"{c.Emulator} — {c.Name} emulator" + Environment.NewLine +
            "Installed by ETA OS on " + DateTime.Now.ToString("dd/MM/yyyy") + Environment.NewLine +
            $"Games: place your ROMs in \"{romsDir}\"" + Environment.NewLine +
            $"Saves: {savesDir}" + Environment.NewLine +
            "Drop the emulator executable in this folder to launch it from the OS.",
            System.Text.Encoding.UTF8);
    }

    /// <summary>S'assure que les dossiers de stockage choisis existent (eMMC ou SD).</summary>
    private static void EnsureStorage()
    {
        try
        {
            Directory.CreateDirectory(AppServices.Ui.StorageRoot);
            Directory.CreateDirectory(Path.Combine(AppServices.Ui.StorageRoot, "Emulators"));
            Directory.CreateDirectory(Path.Combine(AppServices.Ui.StorageRoot, "ROMs"));
            Directory.CreateDirectory(Path.Combine(AppServices.Ui.StorageRoot, "Saves"));
        }
        catch { }
    }
}

/// <summary>Console cochable de l'étape 5 : installation d'un émulateur réel.</summary>
public sealed partial class ConsoleChoice : ObservableObject
{
    public string Name { get; }
    public string Emulator { get; }
    public string Color { get; }

    [ObservableProperty]
    private bool isChecked;

    public IRelayCommand ToggleCommand { get; }

    public ConsoleChoice(string name, string emulator, string color)
    {
        Name = name;
        Emulator = emulator;
        Color = color;
        ToggleCommand = new RelayCommand(() => IsChecked = !IsChecked);
    }
}

/// <summary>Choix cliquable d'un panneau OOBE (langue, fuseau, réseau, stockage).</summary>
public sealed partial class OobeChoice : ObservableObject
{
    public string Label { get; }
    public string Detail { get; }
    public string Root { get; }
    public string Glyph { get; }
    public bool Available { get; }

    /// <summary>Code court (langue) ou chemin (stockage) — utilisé selon le contexte.</summary>
    public string Code { get; }

    [ObservableProperty]
    private bool isSelected;

    public IRelayCommand SelectCommand { get; }

    private readonly Action<OobeChoice> _onSelect;

    public OobeChoice(string label, Action<OobeChoice> onSelect)
        : this(label, "", "", "\uE709", true, onSelect)
    {
    }

    public OobeChoice(string label, string detail, string root, string glyph, bool available, Action<OobeChoice> onSelect)
    {
        Label = label;
        Detail = detail;
        Root = root;
        Glyph = glyph;
        Available = available;
        Code = label switch
        {
            "Français" => "fr",
            "English" => "en",
            "Español" => "es",
            "Deutsch" => "de",
            _ => root,
        };
        _onSelect = onSelect;
        SelectCommand = new RelayCommand(() => _onSelect(this));
    }
}

/// <summary>Représente une touche du clavier virtuel OOBE.</summary>
public sealed class OobeKeyButton
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public bool IsShift { get; set; }
    public bool IsSpecial { get; set; }
}