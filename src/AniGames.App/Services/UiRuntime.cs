using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AniGames.App.Services;

/// <summary>
/// Réglages d'interface persistés (settings.json) avec effets réels :
/// luminosité (overlay), volume (volume système), plein écran, sticks, veille.
/// </summary>
public sealed partial class UiRuntime : ObservableObject
{
    public static UiRuntime Instance { get; } = new();

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AniGames", "settings.json");

    [ObservableProperty]
    private double brightness = 72;

    [ObservableProperty]
    private double volume = 65;

    [ObservableProperty]
    private bool fullscreen = true;

    [ObservableProperty]
    private bool sticksInverted;

    [ObservableProperty]
    private bool autoUpdatesOn = true;

    [ObservableProperty]
    private string consoleName = "ANI-CONSOLE-01";

    [ObservableProperty]
    private bool vibrationEnabled = true;

    [ObservableProperty]
    private double vibrationIntensity = 80;

    [ObservableProperty]
    private string region = "FR";

    /// <summary>
    /// L'écran de premier démarrage (OOBE) a-t-il déjà été réalisé ?
    /// Persisté afin de ne s'afficher qu'une fois.
    /// </summary>
    [ObservableProperty]
    private bool oobeCompleted = true;

    /// <summary>Langue choisie à l'OOBE ("fr", "en", "es", "de") — formatage des dates.</summary>
    [ObservableProperty]
    private string language = "fr";

    /// <summary>Fuseau horaire choisi, ex. "Europe de l'Ouest (UTC+1)".</summary>
    [ObservableProperty]
    private string timezone = "Europe/Paris";

    /// <summary>Racine de stockage choisie à l'OOBE (eMMC ou MicroSD).</summary>
    [ObservableProperty]
    private string storageRoot = @"C:\AniGames";

    /// <summary>Minutes d'inactivité avant veille automatique (0 = jamais).</summary>
    [ObservableProperty]
    private double autoSleepMinutes;

    [ObservableProperty]
    private bool notificationsEnabled = true;

    [ObservableProperty]
    private bool inGameNotifications = true;

    [ObservableProperty]
    private bool motionControls = true;

    [ObservableProperty]
    private double headphoneVolumeLimit = 100;

    // ═══ Nouveaux paramètres (alignés Switch) ═══

    [ObservableProperty]
    private bool airplaneMode;

    [ObservableProperty]
    private bool nfcEnabled = true;

    [ObservableProperty]
    private bool screenLockEnabled;

    [ObservableProperty]
    private bool parentalControlsEnabled;

    [ObservableProperty]
    private bool autoBrightness;

    [ObservableProperty]
    private bool showBatteryPercentage;

    [ObservableProperty]
    private bool monoAudio;

    [ObservableProperty]
    private bool muteOnHeadphoneDisconnect = true;

    [ObservableProperty]
    private bool vividColors = true;

    [ObservableProperty]
    private bool doubleClickZoom;

    [ObservableProperty]
    private bool shareErrorInfo;

    [ObservableProperty]
    private string soundMode = "Stéréo";

    [ObservableProperty]
    private string colorScheme = "Standard";

    // ═══ Propriétés pour settings rework ═══

    [ObservableProperty]
    private int mtu = 1400;

    [ObservableProperty]
    private bool autoConnect;

    [ObservableProperty]
    private bool downloadNotifications = true;

    [ObservableProperty]
    private bool soundNotifications = true;

    /// <summary>Opacité de l'overlay noir appliqué à l'écran (luminosité).</summary>
    [ObservableProperty]
    private double overlayOpacity;

    private DateTime _lastActivity = DateTime.Now;

    public TimeSpan IdleTime => DateTime.Now - _lastActivity;

    public void RegisterActivity() => _lastActivity = DateTime.Now;

    partial void OnBrightnessChanged(double value)
    {
        OverlayOpacity = Math.Clamp((100 - value) / 100.0, 0, 0.8);
        Save();
    }

    partial void OnVolumeChanged(double value)
    {
        AudioVolume.SetSystemVolume(Math.Clamp(value / 100.0, 0, 1));
        Save();
    }

    partial void OnFullscreenChanged(bool value)
    {
        Save();
        AppServices.Shell?.ApplyFullscreen(value);
    }

    partial void OnSticksInvertedChanged(bool value)
    {
        Save();
        AppServices.Input.InvertSticks = value;
    }

    partial void OnAutoSleepMinutesChanged(double value)
    {
        Save();
        RegisterActivity();
    }

    partial void OnNotificationsEnabledChanged(bool value) => Save();
    partial void OnInGameNotificationsChanged(bool value) => Save();
    partial void OnMotionControlsChanged(bool value) => Save();
    partial void OnHeadphoneVolumeLimitChanged(double value) => Save();

    partial void OnAirplaneModeChanged(bool value)
    {
        Save();
        if (value)
        {
            SystemStatusService.SetWifiAdapterEnabled(false);
        }
    }
    partial void OnNfcEnabledChanged(bool value) => Save();
    partial void OnScreenLockEnabledChanged(bool value) => Save();
    partial void OnParentalControlsEnabledChanged(bool value) => Save();
    partial void OnAutoBrightnessChanged(bool value) => Save();
    partial void OnShowBatteryPercentageChanged(bool value) => Save();
    partial void OnMonoAudioChanged(bool value) => Save();
    partial void OnMuteOnHeadphoneDisconnectChanged(bool value) => Save();
    partial void OnVividColorsChanged(bool value) => Save();
    partial void OnDoubleClickZoomChanged(bool value) => Save();
    partial void OnShareErrorInfoChanged(bool value) => Save();
    partial void OnSoundModeChanged(string value) => Save();
    partial void OnColorSchemeChanged(string value) => Save();
    partial void OnMtuChanged(int value) => Save();
    partial void OnAutoConnectChanged(bool value) => Save();
    partial void OnDownloadNotificationsChanged(bool value) => Save();
    partial void OnSoundNotificationsChanged(bool value) => Save();

    partial void OnConsoleNameChanged(string value) => Save();

    partial void OnAutoUpdatesOnChanged(bool value) => Save();

    partial void OnVibrationEnabledChanged(bool value) => Save();

    partial void OnVibrationIntensityChanged(double value) => Save();

    partial void OnRegionChanged(string value) => Save();

    partial void OnOobeCompletedChanged(bool value) => Save();

    partial void OnLanguageChanged(string value) => Save();

    partial void OnTimezoneChanged(string value) => Save();

    partial void OnStorageRootChanged(string value) => Save();

    public UiRuntime()
    {
        Load();
        OverlayOpacity = Math.Clamp((100 - Brightness) / 100.0, 0, 0.8);
    }

    private bool _loading;

    private void Load()
    {
        _loading = true;
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(SettingsPath));
            if (map == null) return;

            if (map.TryGetValue(nameof(Brightness), out var b) && b.ValueKind == JsonValueKind.Number)
                Brightness = Math.Clamp(b.GetDouble(), 0, 100);
            if (map.TryGetValue(nameof(Volume), out var v) && v.ValueKind == JsonValueKind.Number)
                Volume = Math.Clamp(v.GetDouble(), 0, 100);
            if (map.TryGetValue(nameof(Fullscreen), out var f) && (f.ValueKind == JsonValueKind.True || f.ValueKind == JsonValueKind.False))
                Fullscreen = f.GetBoolean();
            if (map.TryGetValue(nameof(SticksInverted), out var si) && (si.ValueKind == JsonValueKind.True || si.ValueKind == JsonValueKind.False))
                SticksInverted = si.GetBoolean();
            if (map.TryGetValue(nameof(AutoUpdatesOn), out var au) && (au.ValueKind == JsonValueKind.True || au.ValueKind == JsonValueKind.False))
                AutoUpdatesOn = au.GetBoolean();
            if (map.TryGetValue(nameof(ConsoleName), out var cn) && cn.ValueKind == JsonValueKind.String)
                ConsoleName = cn.GetString() ?? ConsoleName;
            if (map.TryGetValue(nameof(OobeCompleted), out var oc) && (oc.ValueKind == JsonValueKind.True || oc.ValueKind == JsonValueKind.False))
                OobeCompleted = oc.GetBoolean();
            if (map.TryGetValue(nameof(Language), out var lg) && lg.ValueKind == JsonValueKind.String)
                Language = lg.GetString() ?? Language;
            if (map.TryGetValue(nameof(Timezone), out var tz) && tz.ValueKind == JsonValueKind.String)
                Timezone = tz.GetString() ?? Timezone;
            if (map.TryGetValue(nameof(StorageRoot), out var sr) && sr.ValueKind == JsonValueKind.String)
                StorageRoot = sr.GetString() ?? StorageRoot;
            if (map.TryGetValue(nameof(AutoSleepMinutes), out var asm) && asm.ValueKind == JsonValueKind.Number)
                AutoSleepMinutes = Math.Max(0, asm.GetDouble());
            if (map.TryGetValue(nameof(NotificationsEnabled), out var ne) && (ne.ValueKind == JsonValueKind.True || ne.ValueKind == JsonValueKind.False))
                NotificationsEnabled = ne.GetBoolean();
            if (map.TryGetValue(nameof(InGameNotifications), out var ign) && (ign.ValueKind == JsonValueKind.True || ign.ValueKind == JsonValueKind.False))
                InGameNotifications = ign.GetBoolean();
            if (map.TryGetValue(nameof(MotionControls), out var mc) && (mc.ValueKind == JsonValueKind.True || mc.ValueKind == JsonValueKind.False))
                MotionControls = mc.GetBoolean();
            if (map.TryGetValue(nameof(HeadphoneVolumeLimit), out var hvl) && hvl.ValueKind == JsonValueKind.Number)
                HeadphoneVolumeLimit = Math.Clamp(hvl.GetDouble(), 0, 100);
            if (map.TryGetValue(nameof(VibrationEnabled), out var ve) && (ve.ValueKind == JsonValueKind.True || ve.ValueKind == JsonValueKind.False))
                VibrationEnabled = ve.GetBoolean();
            if (map.TryGetValue(nameof(VibrationIntensity), out var vi) && vi.ValueKind == JsonValueKind.Number)
                VibrationIntensity = Math.Clamp(vi.GetDouble(), 0, 100);
            if (map.TryGetValue(nameof(Region), out var rg) && rg.ValueKind == JsonValueKind.String)
                Region = rg.GetString() ?? Region;
            if (map.TryGetValue(nameof(AirplaneMode), out var am) && (am.ValueKind == JsonValueKind.True || am.ValueKind == JsonValueKind.False))
                AirplaneMode = am.GetBoolean();
            if (map.TryGetValue(nameof(NfcEnabled), out var nf) && (nf.ValueKind == JsonValueKind.True || nf.ValueKind == JsonValueKind.False))
                NfcEnabled = nf.GetBoolean();
            if (map.TryGetValue(nameof(ScreenLockEnabled), out var sl) && (sl.ValueKind == JsonValueKind.True || sl.ValueKind == JsonValueKind.False))
                ScreenLockEnabled = sl.GetBoolean();
            if (map.TryGetValue(nameof(ParentalControlsEnabled), out var pc) && (pc.ValueKind == JsonValueKind.True || pc.ValueKind == JsonValueKind.False))
                ParentalControlsEnabled = pc.GetBoolean();
            if (map.TryGetValue(nameof(AutoBrightness), out var ab) && (ab.ValueKind == JsonValueKind.True || ab.ValueKind == JsonValueKind.False))
                AutoBrightness = ab.GetBoolean();
            if (map.TryGetValue(nameof(ShowBatteryPercentage), out var sb) && (sb.ValueKind == JsonValueKind.True || sb.ValueKind == JsonValueKind.False))
                ShowBatteryPercentage = sb.GetBoolean();
            if (map.TryGetValue(nameof(MonoAudio), out var ma) && (ma.ValueKind == JsonValueKind.True || ma.ValueKind == JsonValueKind.False))
                MonoAudio = ma.GetBoolean();
            if (map.TryGetValue(nameof(MuteOnHeadphoneDisconnect), out var mh) && (mh.ValueKind == JsonValueKind.True || mh.ValueKind == JsonValueKind.False))
                MuteOnHeadphoneDisconnect = mh.GetBoolean();
            if (map.TryGetValue(nameof(VividColors), out var vc) && (vc.ValueKind == JsonValueKind.True || vc.ValueKind == JsonValueKind.False))
                VividColors = vc.GetBoolean();
            if (map.TryGetValue(nameof(DoubleClickZoom), out var dz) && (dz.ValueKind == JsonValueKind.True || dz.ValueKind == JsonValueKind.False))
                DoubleClickZoom = dz.GetBoolean();
            if (map.TryGetValue(nameof(ShareErrorInfo), out var se) && (se.ValueKind == JsonValueKind.True || se.ValueKind == JsonValueKind.False))
                ShareErrorInfo = se.GetBoolean();
            if (map.TryGetValue(nameof(SoundMode), out var sm) && sm.ValueKind == JsonValueKind.String)
                SoundMode = sm.GetString() ?? SoundMode;
            if (map.TryGetValue(nameof(ColorScheme), out var cs) && cs.ValueKind == JsonValueKind.String)
                ColorScheme = cs.GetString() ?? ColorScheme;
            if (map.TryGetValue(nameof(Mtu), out var mtuVal) && mtuVal.ValueKind == JsonValueKind.Number)
                Mtu = Math.Clamp(mtuVal.GetInt32(), 576, 9000);
            if (map.TryGetValue(nameof(AutoConnect), out var ac) && (ac.ValueKind == JsonValueKind.True || ac.ValueKind == JsonValueKind.False))
                AutoConnect = ac.GetBoolean();
            if (map.TryGetValue(nameof(DownloadNotifications), out var dn) && (dn.ValueKind == JsonValueKind.True || dn.ValueKind == JsonValueKind.False))
                DownloadNotifications = dn.GetBoolean();
            if (map.TryGetValue(nameof(SoundNotifications), out var sn) && (sn.ValueKind == JsonValueKind.True || sn.ValueKind == JsonValueKind.False))
                SoundNotifications = sn.GetBoolean();
        }
        catch
        {
            // Fichier illisible : on repart des valeurs par défaut.
        }
        finally
        {
            _loading = false;
        }
    }

    private void Save()
    {
        if (_loading) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var map = new Dictionary<string, object>
            {
                [nameof(Brightness)] = Brightness,
                [nameof(Volume)] = Volume,
                [nameof(Fullscreen)] = Fullscreen,
                [nameof(SticksInverted)] = SticksInverted,
                [nameof(AutoUpdatesOn)] = AutoUpdatesOn,
                [nameof(ConsoleName)] = ConsoleName,
                [nameof(OobeCompleted)] = OobeCompleted,
                [nameof(Language)] = Language,
                [nameof(Timezone)] = Timezone,
                [nameof(StorageRoot)] = StorageRoot,
                [nameof(AutoSleepMinutes)] = AutoSleepMinutes,
                [nameof(NotificationsEnabled)] = NotificationsEnabled,
                [nameof(InGameNotifications)] = InGameNotifications,
                [nameof(MotionControls)] = MotionControls,
                [nameof(HeadphoneVolumeLimit)] = HeadphoneVolumeLimit,
                [nameof(VibrationEnabled)] = VibrationEnabled,
                [nameof(VibrationIntensity)] = VibrationIntensity,
                [nameof(Region)] = Region,
                [nameof(AirplaneMode)] = AirplaneMode,
                [nameof(NfcEnabled)] = NfcEnabled,
                [nameof(ScreenLockEnabled)] = ScreenLockEnabled,
                [nameof(ParentalControlsEnabled)] = ParentalControlsEnabled,
                [nameof(AutoBrightness)] = AutoBrightness,
                [nameof(ShowBatteryPercentage)] = ShowBatteryPercentage,
                [nameof(MonoAudio)] = MonoAudio,
                [nameof(MuteOnHeadphoneDisconnect)] = MuteOnHeadphoneDisconnect,
                [nameof(VividColors)] = VividColors,
                [nameof(DoubleClickZoom)] = DoubleClickZoom,
                [nameof(ShareErrorInfo)] = ShareErrorInfo,
                [nameof(SoundMode)] = SoundMode,
                [nameof(ColorScheme)] = ColorScheme,
                [nameof(Mtu)] = Mtu,
                [nameof(AutoConnect)] = AutoConnect,
                [nameof(DownloadNotifications)] = DownloadNotifications,
                [nameof(SoundNotifications)] = SoundNotifications,
            };
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(map));
        }
        catch
        {
            // Rien à faire : persistance best-effort.
        }
    }
}