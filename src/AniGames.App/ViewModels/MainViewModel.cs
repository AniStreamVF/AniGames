using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>
/// VM racine de la coquille (Ani OS). Câble top bar, navigation principale,
/// centre rapide, overlay de jeu et orchestration du contenu courant.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly NavigationService _nav;
    private readonly DispatcherTimer _clock;
    private readonly DispatcherTimer _sleepCheck;

    [ObservableProperty]
    private string timeHours = "00";

    [ObservableProperty]
    private string timeMinutes = "00";

    [ObservableProperty]
    private string timeAmPm = "AM";

    [ObservableProperty]
    private string dateText = string.Empty;

    [ObservableProperty]
    private string profileName = "Utilisateur";

    [ObservableProperty]
    private string avatarGlyph = "\uE77B";

    [ObservableProperty]
    private string avatarColor = "#FFFFFF";

    /// <summary>Couleur de profil TOUJOURS valide (retour à une teinte par défaut si cassée).</summary>
    public SolidColorBrush AvatarBrush
    {
        get
        {
            try
            {
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString(AvatarColor));
            }
            catch
            {
                return new SolidColorBrush(Color.FromRgb(0x6C, 0x8C, 0xFF));
            }
        }
    }

    partial void OnAvatarColorChanged(string value) => OnPropertyChanged(nameof(AvatarBrush));

    [ObservableProperty]
    private int batteryPercent = 100;

    /// <summary>Faux sur un PC fixe sans batterie : l'indicateur est alors masqué.</summary>
    [ObservableProperty]
    private bool hasBattery;

    [ObservableProperty]
    private bool wifiOn;

    [ObservableProperty]
    private bool quickSettingsOpen;

    [ObservableProperty]
    private object? currentPage;

    [ObservableProperty]
    private bool gameOverlayOpen;

    [ObservableProperty]
    private bool sleepMode;

    [ObservableProperty]
    private bool homeMenuOpen;

    /// <summary>Assistante de premier démarrage (OOBE) affichée au-dessus de tout.</summary>
    [ObservableProperty]
    private bool oobeActive;

    public OobeViewModel? Oobe { get; private set; }

    [ObservableProperty]
    private AppSection section = AppSection.Accueil;

    public HomeViewModel Home { get; }
    public LibraryViewModel Library { get; }
    public ShopViewModel Shop { get; }
    public SettingsViewModel Settings { get; }
    public ProfileViewModel Profile { get; }
    public MediaViewModel Media { get; }
    public ControllersViewModel Controllers { get; }
    public QuickSettingsViewModel QuickSettings { get; }
    public InGameOverlayViewModel InGameOverlay { get; } = new();
    public HomeMenuViewModel HomeMenu { get; } = new();
    public DownloadViewModel Downloads { get; }
    public QuickResumeViewModel QuickResume { get; }
    public ThemeSelectorViewModel ThemeSelector { get; }
    public StorageViewModel Storage { get; }

    public MainViewModel()
    {
        _nav = AppServices.Navigation;
        _nav.Changed += OnNavigationChanged;
        AppServices.OnMetadataUpdated += OnMetadataUpdated;

        Home = new HomeViewModel();
        Library = new LibraryViewModel();
        Shop = new ShopViewModel();
        Settings = new SettingsViewModel();
        Profile = new ProfileViewModel();
        Media = new MediaViewModel();
        Controllers = new ControllersViewModel();
        QuickSettings = new QuickSettingsViewModel();
        Downloads = new DownloadViewModel(AppServices.DownloadManager);
        QuickResume = new QuickResumeViewModel();
        ThemeSelector = new ThemeSelectorViewModel();
        Storage = new StorageViewModel();

        // Load from UserProfileService with error handling
        try
        {
            var profile = AppServices.UserProfile.Profile;
            ProfileName = profile.Username;
            AvatarGlyph = profile.AvatarGlyph;
            AvatarColor = profile.AvatarColor;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MAINVM] Erreur chargement profil: {ex.Message}");
            ProfileName = "Utilisateur";
            AvatarGlyph = "\uE77B";
            AvatarColor = "#6C8CFF";
        }

        ApplyProfile();

        // L'OOBE (premier démarrage) est désactivé : l'app démarre directement
        // sur l'accueil, le réglage de stockage/consoles reste dans les réglages.
        AppServices.Ui.OobeCompleted = true;

        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += UpdateClock;
        _clock.Start();

        _sleepCheck = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _sleepCheck.Tick += CheckSleepMode;
        _sleepCheck.Start();

        // Mode debug : lancer "AniGames.App.exe --shop" pour ouvrir une page précise.
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1)
        {
            var page = args[1].TrimStart('-');
            if (Enum.TryParse<AppSection>(page, true, out var target))
                _nav.Navigate(target);
        }
    }

    private void ApplyProfile()
    {
        try
        {
            // Always use UserProfileService as the source of truth
            var profile = AppServices.UserProfile.Profile;
            ProfileName = profile.Username;
            AvatarGlyph = profile.AvatarGlyph;
            AvatarColor = profile.AvatarColor;
            ApplySection(AppSection.Accueil);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MAINVM] Erreur ApplyProfile: {ex.Message}");
            // Fallback to default values
            ProfileName = "Utilisateur";
            AvatarGlyph = "\uE77B";
            AvatarColor = "#6C8CFF";
            ApplySection(AppSection.Accueil);
        }
    }

    private void ApplySection(AppSection section)
    {
        _nav.Navigate(section);
    }

    private void UpdateClock(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        TimeHours = now.ToString("hh");
        TimeMinutes = now.ToString("mm");
        TimeAmPm = now.ToString("tt");
        DateText = now.ToString("dddd, d MMMM yyyy", CurrentUiCulture());

        // Indicateurs réels de la barre d'état (batterie, Wi-Fi).
        var battery = SystemStatusService.GetBatteryPercent();
        HasBattery = battery.HasValue;
        if (battery.HasValue)
            BatteryPercent = battery.Value;
        WifiOn = SystemStatusService.GetWifiOn();
    }

    /// <summary>Culture d'affichage des dates, issue de la langue choisie dans les réglages.</summary>
    private static System.Globalization.CultureInfo CurrentUiCulture()
    {
        try { return System.Globalization.CultureInfo.GetCultureInfo(AppServices.Ui.Language); }
        catch { return System.Globalization.CultureInfo.GetCultureInfo("fr-FR"); }
    }

    private void CheckSleepMode(object? sender, EventArgs e)
    {
        var minutes = AppServices.Ui.AutoSleepMinutes;
        if (minutes > 0 && AppServices.Ui.IdleTime.TotalMinutes >= minutes && !_nav.IsSleeping && !OobeActive)
        {
            ToastService.Instance.Info("Auto Sleep", "No activity detected.");
            _nav.Sleep();
        }
    }

    private void OnNavigationChanged(object? sender, EventArgs e)
    {
        System.Diagnostics.Debug.WriteLine($"[MAINVM] OnNavigationChanged appelé");
        System.Diagnostics.Debug.WriteLine($"[MAINVM] Section: {_nav.Section}");
        System.Diagnostics.Debug.WriteLine($"[MAINVM] SelectedGame: {_nav.SelectedGame?.Title ?? "NULL"}");
        System.Diagnostics.Debug.WriteLine($"[MAINVM] IsOverlayOpen: {_nav.IsOverlayOpen}");
        System.Diagnostics.Debug.WriteLine($"[MAINVM] IsQuickSettingsOpen: {_nav.IsQuickSettingsOpen}");

        Section = _nav.Section;
        GameOverlayOpen = _nav.IsOverlayOpen;
        QuickSettingsOpen = _nav.IsQuickSettingsOpen;

        CurrentPage = Section switch
        {
            AppSection.Accueil => Home,
            AppSection.Bibliotheque => Library,
            AppSection.Shop => Shop,
            AppSection.Parametres => Settings,
            AppSection.Media => Media,
            AppSection.Manettes => Controllers,
            AppSection.Profil => Profile,
            AppSection.QuickResume => QuickResume,
            AppSection.Themes => ThemeSelector,
            AppSection.Storage => Storage,
            _ => Home
        };

        if (_nav.SelectedGame != null)
        {
            System.Diagnostics.Debug.WriteLine($"[MAINVM] Navigation vers détails du jeu: {_nav.SelectedGame.Title}");
            var detail = new GameDetailViewModel(_nav.SelectedGame);
            CurrentPage = detail;
        }

        OnPropertyChanged(nameof(CurrentPage));
    }

    private void OnMetadataUpdated()
    {
        Home.RefreshGames();
        Shop.Rebuild();
        Library.Rebuild();
    }

    [RelayCommand]
    private void NavigateToSection(string section)
    {
        var s = section switch
        {
            "Accueil" => AppSection.Accueil,
            "Bibliotheque" => AppSection.Bibliotheque,
            "Shop" => AppSection.Shop,
            "Parametres" => AppSection.Parametres,
            "Media" => AppSection.Media,
            "Profil" => AppSection.Profil,
            "Manettes" => AppSection.Manettes,
            "QuickResume" => AppSection.QuickResume,
            "Themes" => AppSection.Themes,
            "Storage" => AppSection.Storage,
            _ => AppSection.Accueil,
        };
        _nav.Navigate(s);
    }

    [RelayCommand]
    private void QuickSettingsToggle()
    {
        _nav.ToggleQuickSettings();
    }

    [RelayCommand]
    private void AddGame()
    {
        ToastService.Instance.Info("Add Game",
            "In the final version, import ROMs from your emulators.");
    }

    [RelayCommand]
    public void FinishOobe()
    {
        OobeActive = false;
        ApplyProfile();
        ToastService.Instance.Success("Setup complete", "AniGames is ready!");
    }

    [RelayCommand]
    public void WakeCommand()
    {
        if (_nav.IsSleeping)
        {
            _nav.Wake();
            ToastService.Instance.Info("Wake", "The console is back.");
        }
    }

    [RelayCommand]
    public void CloseOverlayCommand()
    {
        _nav.CloseOverlay();
    }
}
