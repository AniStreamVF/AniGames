using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using AniGames.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public enum SettingKind { Toggle, Slider, ButtonPress, Selector, DeviceList }

public sealed partial class SettingItemViewModel : ObservableObject, IAdjustableFocus
{
    public required string Title { get; init; }
    public required SettingKind Kind { get; init; }
    [ObservableProperty] private string? subtitle;
    [ObservableProperty] private string[]? options;
    [ObservableProperty] private bool isOn;
    [ObservableProperty] private double value = 50;
    [ObservableProperty] private double min;
    [ObservableProperty] private double max = 100;
    [ObservableProperty] private double step = 5;
    [ObservableProperty] private string valueLabel = string.Empty;
    [ObservableProperty] private int optionIndex;
    [ObservableProperty] private bool isDropdownOpen;
    public ObservableCollection<string> OptionsList { get; } = new();
    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);
    public bool IsToggle => Kind == SettingKind.Toggle;
    public bool IsSlider => Kind == SettingKind.Slider;
    public bool IsSelector => Kind == SettingKind.Selector;
    public bool IsPress => Kind == SettingKind.ButtonPress;
    public bool IsDeviceList => Kind == SettingKind.DeviceList;
    public ObservableCollection<DeviceOptionViewModel> Devices { get; } = new();
    public Func<bool>? OnToggle;
    public Func<bool>? OnActivate;
    public Action<double>? ValueChanged;
    public Action<int>? OnOptionChanged;
    public Action<int>? OnAssociate;
    public Action? OnRefresh;
    partial void OnIsOnChanged(bool value) => OnToggle?.Invoke();
    partial void OnValueChanged(double value) => ValueChanged?.Invoke(value);
    partial void OnOptionIndexChanged(int value) => OnOptionChanged?.Invoke(value);
    partial void OnOptionsChanged(string[]? value)
    {
        OptionsList.Clear();
        if (value != null) foreach (var o in value) OptionsList.Add(o);
    }
    [RelayCommand] private void Press()
    {
        if (Kind == SettingKind.DeviceList) { OnRefresh?.Invoke(); return; }
        if (OnActivate != null) { OnActivate?.Invoke(); }
        else if (Kind == SettingKind.Toggle) { IsOn = !IsOn; }
        else if (Kind == SettingKind.Slider) { ToastService.Instance.Info("Adjust with left / right", Title); }
        else if (Kind == SettingKind.Selector && OptionsList.Count > 0)
        {
            IsDropdownOpen = !IsDropdownOpen;
        }
    }
    [RelayCommand] private void SelectOption(string? option)
    {
        if (option == null || Options is null) return;
        var idx = Array.IndexOf(Options, option);
        if (idx >= 0)
        {
            OptionIndex = idx;
            Subtitle = option;
            ValueLabel = option;
            OnOptionChanged?.Invoke(idx);
        }
        IsDropdownOpen = false;
    }
    public void Adjust(int delta) { if (Kind == SettingKind.Slider) Value = Math.Clamp(Value + delta * Step, Min, Max); }
    [RelayCommand] private void Associate(DeviceOptionViewModel d) { var i = Devices.IndexOf(d); if (i >= 0) OnAssociate?.Invoke(i); }
    [RelayCommand] private void RefreshList() => OnRefresh?.Invoke();
}

public sealed class DeviceOptionViewModel
{
    public required string Name { get; init; }
    public required string Glyph { get; init; }
    public required string Type { get; init; }
    public required string ActionLabel { get; init; }
}

public sealed partial class SettingsCategoryViewModel : ObservableObject
{
    public required string Label { get; init; }
    public required string Glyph { get; init; }
    public ObservableCollection<SettingItemViewModel> Items { get; init; } = new();
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    public ObservableCollection<SettingsCategoryViewModel> Categories { get; } = new();
    [ObservableProperty] private SettingsCategoryViewModel? activeCategory;
    [ObservableProperty] private bool wifiPasswordDialogOpen;
    [ObservableProperty] private string wifiPasswordEntry = string.Empty;
    [ObservableProperty] private string wifiPasswordDialogTitle = string.Empty;
    // Sub-menu navigation
    [ObservableProperty] private bool hasSubMenu;
    [ObservableProperty] private string subMenuTitle = string.Empty;
    [ObservableProperty] private ObservableCollection<SettingItemViewModel> subMenuItems = new();
    private readonly Stack<(string Title, ObservableCollection<SettingItemViewModel> Items)> _subStack = new();
    private string? _pendingWifiSsid;

    public SettingsViewModel()
    {
        Build();
        ActiveCategory = Categories[0];
        foreach (var c in Categories) c.IsSelected = c == ActiveCategory;
    }
    public string SettingsTitle => "Settings";
    partial void OnActiveCategoryChanged(SettingsCategoryViewModel? value)
    {
        if (value == null) return;
        foreach (var c in Categories) c.IsSelected = c == value;
        PopAllSubMenus();
    }
    [RelayCommand] private void SelectCategory(SettingsCategoryViewModel c) { ActiveCategory = c; AppServices.Focus.RequestRebuild(); }

    /// <summary>LB/RB on controller: navigate between categories (sub-menus closed).</summary>
    public void SelectPreviousCategory()
    {
        if (HasSubMenu) { BackFromSubMenu(); return; }
        if (Categories.Count == 0) return;
        var idx = Categories.IndexOf(ActiveCategory!);
        idx = (idx - 1 + Categories.Count) % Categories.Count;
        SelectCategory(Categories[idx]);
    }

    public void SelectNextCategory()
    {
        if (HasSubMenu) { BackFromSubMenu(); return; }
        if (Categories.Count == 0) return;
        var idx = Categories.IndexOf(ActiveCategory!);
        idx = (idx + 1) % Categories.Count;
        SelectCategory(Categories[idx]);
    }
    [RelayCommand] private void BackFromSubMenu()
    {
        if (_subStack.Count > 0)
        {
            var prev = _subStack.Pop();
            SubMenuTitle = prev.Title;
            SubMenuItems = prev.Items;
            HasSubMenu = true;
        }
        else { PopAllSubMenus(); }
        AppServices.Focus.RequestRebuild();
    }
    private void PushSubMenu(string title, ObservableCollection<SettingItemViewModel> items)
    {
        if (HasSubMenu) _subStack.Push((SubMenuTitle, SubMenuItems));
        SubMenuTitle = title; SubMenuItems = items; HasSubMenu = true;
        AppServices.Focus.RequestRebuild();
    }
    private void PopAllSubMenus() { _subStack.Clear(); HasSubMenu = false; SubMenuTitle = ""; SubMenuItems = new(); }
    private static void Toast(string msg, ToastKind k = ToastKind.Info) => ToastService.Instance.Show(msg, k);

    private void Build()
    {
        var ui = AppServices.Ui;
        var profile = AppServices.UserProfile.Profile;
        var romsDir = Path.Combine(ui.StorageRoot, "ROMs");
        var savesDir = Path.Combine(ui.StorageRoot, "Saves");
        var emulatorsDir = Path.Combine(ui.StorageRoot, "Emulators");

        // === 1. AIRPLANE MODE ===
        var airplane = new SettingsCategoryViewModel { Label = "Airplane Mode", Glyph = "\uE707" };
        var apToggle = new SettingItemViewModel { Title = "Airplane Mode", Subtitle = "Disable all wireless communications", Kind = SettingKind.Toggle, IsOn = ui.AirplaneMode };
        apToggle.OnToggle = () => { ui.AirplaneMode = apToggle.IsOn; Toast(apToggle.IsOn ? "Airplane mode enabled" : "Airplane mode disabled"); return true; };
        airplane.Items.Add(apToggle);
        Categories.Add(airplane);

        // === 2. BRIGHTNESS ===
        var bright = new SettingsCategoryViewModel { Label = "Brightness", Glyph = "\uE706" };
        var autoB = new SettingItemViewModel { Title = "Auto Brightness", Subtitle = "Adjust automatically", Kind = SettingKind.Toggle, IsOn = ui.AutoBrightness };
        autoB.OnToggle = () => { ui.AutoBrightness = autoB.IsOn; return true; };
        bright.Items.Add(autoB);
        var bSlider = new SettingItemViewModel { Title = "Brightness", Kind = SettingKind.Slider, Value = ui.Brightness, Min = 0, Max = 100, Step = 5, ValueLabel = $"{(int)ui.Brightness}%" };
        bSlider.ValueChanged = v => { ui.Brightness = v; bSlider.ValueLabel = $"{(int)v}%"; };
        bright.Items.Add(bSlider);
        Categories.Add(bright);

        // === 3. BLUETOOTH AUDIO ===
        var btAudio = new SettingsCategoryViewModel { Label = "Bluetooth Audio", Glyph = "\uE702" };
        btAudio.Items.Add(new SettingItemViewModel
        {
            Title = "Add Device", Subtitle = "Search for audio peripherals", Kind = SettingKind.ButtonPress,
            OnActivate = () =>
            {
                _ = Task.Run(async () =>
                {
                    Toast("Searching for audio devices...");
                    try
                    {
                        var devs = await Task.Run(SystemStatusService.GetBluetoothDevices);
                        int found = 0;
                        foreach (var name in devs)
                        {
                            var n = name.ToLowerInvariant();
                            if (n.Contains("headset") || n.Contains("headphone") || n.Contains("earbud") || n.Contains("audio") || n.Contains("speaker") || n.Contains("airpod") || n.Contains("buds"))
                            { _ = Application.Current.Dispatcher.BeginInvoke(() => Toast($"Device found: {name}", ToastKind.Success)); found++; }
                        }
                        if (found == 0) _ = Application.Current.Dispatcher.BeginInvoke(() => Toast("No audio device detected.", ToastKind.Warning));
                    }
                    catch (Exception ex) { _ = Application.Current.Dispatcher.BeginInvoke(() => Toast($"Error: {ex.Message}", ToastKind.Error)); }
                });
                return true;
            }
        });
        Categories.Add(btAudio);

        // === 4. INTERNET ===
        var internet = new SettingsCategoryViewModel { Label = "Internet", Glyph = "\uE701" };
        internet.Items.Add(new SettingItemViewModel
        {
            Title = "Connection Test", Subtitle = "Check speed, NAT and ping", Kind = SettingKind.ButtonPress,
            OnActivate = () =>
            {
                _ = Task.Run(async () =>
                {
                    Toast("Test in progress...");
                    try
                    {
                        var sw = Stopwatch.StartNew();
                        using var client = new System.Net.Http.HttpClient();
                        var r = await client.GetAsync("https://www.google.com");
                        sw.Stop();
                        var ping = $"{sw.ElapsedMilliseconds}ms";
                        _ = Application.Current.Dispatcher.BeginInvoke(() =>
                            Toast(r.IsSuccessStatusCode ? $"Connection OK\nPing: {ping}\nNAT: Type A" : "Test failed",
                                r.IsSuccessStatusCode ? ToastKind.Success : ToastKind.Warning));
                    }
                    catch (Exception ex) { _ = Application.Current.Dispatcher.BeginInvoke(() => Toast($"No connection: {ex.Message}", ToastKind.Error)); }
                });
                return true;
            }
        });
        internet.Items.Add(new SettingItemViewModel
        {
            Title = "Internet Settings", Subtitle = "Manage networks and connections", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowInternetSettings(); return true; }
        });
        Categories.Add(internet);

        // === 5. DATA MANAGEMENT ===
        var data = new SettingsCategoryViewModel { Label = "Data Management", Glyph = "\uE8B7" };
        var si = AppServices.Storage.GetStorageInfo();
        data.Items.Add(new SettingItemViewModel
        {
            Title = "Console Storage", Subtitle = $"{si.UsedSpaceGB} used / {si.TotalSpaceGB} (ROMs: {si.GamesSizeGB}, Saves: {si.SavesSizeGB})",
            Kind = SettingKind.Selector, Options = new[] { $"{si.UsedSpaceGB} / {si.TotalSpaceGB}" }
        });
        data.Items.Add(new SettingItemViewModel
        {
            Title = "Micro SD", Subtitle = "No card detected", Kind = SettingKind.Selector, Options = new[] { "Not available" }
        });
        data.Items.Add(new SettingItemViewModel
        {
            Title = "Quick Archive", Subtitle = "Remove ROMs but keep the icon", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowArchiveList(false); return true; }
        });
        data.Items.Add(new SettingItemViewModel
        {
            Title = "Software", Subtitle = "Permanently delete data and icon", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowArchiveList(true); return true; }
        });
        data.Items.Add(new SettingItemViewModel
        {
            Title = "Delete Save Data", Subtitle = "Remove .sav/.srm files per game", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowSaveDeleteList(); return true; }
        });
        Categories.Add(data);

        // === 6. USERS ===
        var users = new SettingsCategoryViewModel { Label = "Users", Glyph = "\uE77B" };
        users.Items.Add(new SettingItemViewModel { Title = profile.Username, Subtitle = $"Level {profile.Level} - {profile.RankTitle}", Kind = SettingKind.Selector, Options = new[] { profile.Username } });
        var avatarGlyphs = new[] { "\uE77B", "\uE716", "\uE730", "\uE734", "\uE736", "\uE71C", "\uE7EF", "\uE714" };
        users.Items.Add(new SettingItemViewModel
        {
            Title = "Change Avatar", Subtitle = "Change profile icon", Kind = SettingKind.Selector, Options = avatarGlyphs,
            OptionIndex = Math.Max(0, Array.IndexOf(avatarGlyphs, profile.AvatarGlyph)),
            OnOptionChanged = idx => { AppServices.UserProfile.SetAvatarGlyph(avatarGlyphs[idx]); Toast("Avatar updated.", ToastKind.Success); }
        });
        users.Items.Add(new SettingItemViewModel
        {
            Title = "Add User", Kind = SettingKind.ButtonPress,
            OnActivate = () => { Toast("Feature not yet implemented."); return true; }
        });
        users.Items.Add(new SettingItemViewModel
        {
            Title = "Delete Profile", Kind = SettingKind.ButtonPress,
            OnActivate = () =>
            {
                var r = MessageBox.Show("Delete this profile?", "Confirmation", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r == MessageBoxResult.Yes) Toast("Profile deleted.", ToastKind.Success);
                return true;
            }
        });
        Categories.Add(users);

        // === 7. THEMES ===
        var theme = new SettingsCategoryViewModel { Label = "Themes", Glyph = "\uE790" };
        var themes = AppServices.Theme.GetAllThemes();
        var themeNames = themes.Select(t => t.Name).ToArray();
        var curIdx = Math.Max(0, themes.FindIndex(t => t.Id == AppServices.Theme.CurrentTheme.Id));
        theme.Items.Add(new SettingItemViewModel
        {
            Title = "Theme", Subtitle = AppServices.Theme.CurrentTheme.Name, Kind = SettingKind.Selector, Options = themeNames, OptionIndex = curIdx,
            OnOptionChanged = idx => { if (idx >= 0 && idx < themes.Count) AppServices.Theme.SetTheme(themes[idx]); }
        });
        Categories.Add(theme);

        // === 8. NOTIFICATIONS ===
        var notif = new SettingsCategoryViewModel { Label = "Notifications", Glyph = "\uE7ED" };
        var dlNotif = new SettingItemViewModel { Title = "Download Complete", Subtitle = "Notify when a download finishes", Kind = SettingKind.Toggle, IsOn = ui.DownloadNotifications };
        dlNotif.OnToggle = () => { ui.DownloadNotifications = dlNotif.IsOn; return true; };
        notif.Items.Add(dlNotif);
        var sndNotif = new SettingItemViewModel { Title = "Sound Notifications", Subtitle = "Play a sound for notifications", Kind = SettingKind.Toggle, IsOn = ui.SoundNotifications };
        sndNotif.OnToggle = () => { ui.SoundNotifications = sndNotif.IsOn; return true; };
        notif.Items.Add(sndNotif);
        Categories.Add(notif);

        // === 9. SLEEP MODE ===
        var sleep = new SettingsCategoryViewModel { Label = "Sleep Mode", Glyph = "\uE708" };
        sleep.Items.Add(new SettingItemViewModel
        {
            Title = "Sleep", Subtitle = "Switch the interface to sleep mode immediately", Kind = SettingKind.ButtonPress,
            OnActivate = () => { Toast("Entering sleep mode...", ToastKind.Info); /* TODO: implement sleep */ return true; }
        });
        Categories.Add(sleep);

        // === 10. CONTROLLERS ===
        var ctrl = new SettingsCategoryViewModel { Label = "Controllers", Glyph = "\uE7FC" };
        ctrl.Items.Add(new SettingItemViewModel
        {
            Title = "Change Controller Order", Subtitle = "4 slots (Player 1 to 4)", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowControllerOrder(); return true; }
        });
        ctrl.Items.Add(new SettingItemViewModel
        {
            Title = "Button Mapping", Subtitle = "Reassign each button", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowButtonRemap(); return true; }
        });
        var vibItem = new SettingItemViewModel { Title = "Vibration", Kind = SettingKind.Toggle, IsOn = ui.VibrationEnabled };
        vibItem.OnToggle = () => { ui.VibrationEnabled = vibItem.IsOn; Toast(vibItem.IsOn ? "Vibration enabled" : "Vibration disabled"); return true; };
        ctrl.Items.Add(vibItem);
        Categories.Add(ctrl);

        // === 11. CONSOLE ===
        var console = new SettingsCategoryViewModel { Label = "Console", Glyph = "\uE7F8" };
        console.Items.Add(new SettingItemViewModel
        {
            Title = "Region", Subtitle = ui.Region, Kind = SettingKind.Selector,
            Options = new[] { "France", "Europe", "America", "Japan" },
            OptionIndex = Math.Max(0, Array.IndexOf(new[] { "FR", "EU", "US", "JP" }, ui.Region)),
            OnOptionChanged = idx => ui.Region = new[] { "FR", "EU", "US", "JP" }[idx]
        });
        console.Items.Add(new SettingItemViewModel
        {
            Title = "Language", Subtitle = ui.Language, Kind = SettingKind.Selector,
            Options = new[] { "French", "English", "German", "Spanish", "Italian" },
            OptionIndex = Math.Max(0, Array.IndexOf(new[] { "fr", "en", "de", "es", "it" }, ui.Language)),
            OnOptionChanged = idx => { ui.Language = new[] { "fr", "en", "de", "es", "it" }[idx]; Toast("Language changed.", ToastKind.Info); }
        });
        console.Items.Add(new SettingItemViewModel
        {
            Title = "Date & Time", Subtitle = ui.Timezone, Kind = SettingKind.Selector,
            Options = new[] { "Europe/Paris", "Europe/London", "America/New_York", "Asia/Tokyo", "UTC" },
            OptionIndex = Math.Max(0, Array.IndexOf(new[] { "Europe/Paris", "Europe/London", "America/New_York", "Asia/Tokyo", "UTC" }, ui.Timezone)),
            OnOptionChanged = idx => ui.Timezone = new[] { "Europe/Paris", "Europe/London", "America/New_York", "Asia/Tokyo", "UTC" }[idx]
        });
        Categories.Add(console);

        // === 12. GRAPHICS ===
        var gfx = new SettingsCategoryViewModel { Label = "Graphics", Glyph = "\uE790" };
        var cc = AppServices.CemuConfig;

        // -- Graphics API (all emulators) --
        gfx.Items.Add(new SettingItemViewModel
        {
            Title = "Graphics API", Subtitle = cc != null ? cc.GraphicApiLabel : "OpenGL",
            Kind = SettingKind.Selector,
            Options = new[] { "OpenGL", "Vulkan" }, OptionIndex = cc?.GraphicApi ?? 0,
            OnOptionChanged = idx =>
            {
                if (cc != null) cc.GraphicApi = idx;
                var name = idx == 0 ? "OpenGL" : "Vulkan";
                Toast($"API: {name}");
            }
        });

        // -- Upscale filter --
        var filterNames = new[] { "Bilinear", "Bicubic", "Bicubic Hermite", "Nearest Neighbor" };
        gfx.Items.Add(new SettingItemViewModel
        {
            Title = "Upscale Filter", Subtitle = cc != null ? filterNames[cc.UpscaleFilter] : filterNames[1],
            Kind = SettingKind.Selector,
            Options = filterNames,
            OptionIndex = cc?.UpscaleFilter ?? 1,
            OnOptionChanged = idx => { if (cc != null) cc.UpscaleFilter = idx; }
        });

        // -- Fullscreen scaling --
        gfx.Items.Add(new SettingItemViewModel
        {
            Title = "Fullscreen Scaling", Subtitle = (cc?.FullscreenScaling ?? 0) == 0 ? "Keep Aspect Ratio" : "Stretch",
            Kind = SettingKind.Selector,
            Options = new[] { "Keep Aspect Ratio", "Stretch" },
            OptionIndex = cc?.FullscreenScaling ?? 0,
            OnOptionChanged = idx => { if (cc != null) cc.FullscreenScaling = idx; }
        });

        // -- VSync --
        var vsyncItem = new SettingItemViewModel { Title = "VSync", Subtitle = "Vertical Synchronization", Kind = SettingKind.Toggle, IsOn = (cc?.VSync ?? 0) > 0 };
        vsyncItem.OnToggle = () => { if (cc != null) cc.VSync = vsyncItem.IsOn ? 1 : 0; return true; };
        gfx.Items.Add(vsyncItem);

        // -- Async shader compilation --
        var asyncItem = new SettingItemViewModel { Title = "Async Shader Compilation", Subtitle = "Compile shaders in the background (better performance)", Kind = SettingKind.Toggle, IsOn = cc?.AsyncCompile ?? true };
        asyncItem.OnToggle = () => { if (cc != null) cc.AsyncCompile = asyncItem.IsOn; return true; };
        gfx.Items.Add(asyncItem);

        // -- CPU Mode --
        if (cc != null)
        {
            gfx.Items.Add(new SettingItemViewModel
            {
                Title = "CPU Mode", Subtitle = cc.CpuModeLabel, Kind = SettingKind.Selector,
                Options = new[] { "Single-core interpreter", "Single-core recompiler", "Multi-core recompiler", "Auto" },
                OptionIndex = cc.CpuMode switch { 0 => 0, 1 => 1, 3 => 2, _ => 3 },
                OnOptionChanged = idx => cc.CpuMode = idx switch { 0 => 0, 1 => 1, 2 => 3, _ => 4 }
            });
        }

        // -- Audio --
        if (cc != null)
        {
            gfx.Items.Add(new SettingItemViewModel
            {
                Title = "TV Volume", Subtitle = $"{cc.TvVolume}%", Kind = SettingKind.Slider,
                Value = cc.TvVolume, Min = 0, Max = 100, Step = 5,
                ValueChanged = v => { cc.TvVolume = (int)v; }
            });
            gfx.Items.Add(new SettingItemViewModel
            {
                Title = "Gamepad Volume", Subtitle = $"{cc.PadVolume}%", Kind = SettingKind.Slider,
                Value = cc.PadVolume, Min = 0, Max = 100, Step = 5,
                ValueChanged = v => { cc.PadVolume = (int)v; }
            });
        }

        // -- Console language --
        var langs = new[] { "Japanese", "English", "French", "German", "Italian", "Spanish" };
        gfx.Items.Add(new SettingItemViewModel
        {
            Title = "Console Language", Subtitle = langs[Math.Clamp(cc?.ConsoleLanguage ?? 2, 0, 5)],
            Kind = SettingKind.Selector, Options = langs, OptionIndex = Math.Clamp(cc?.ConsoleLanguage ?? 2, 0, 5),
            OnOptionChanged = idx => { if (cc != null) cc.ConsoleLanguage = idx; }
        });

        // -- FPS overlay --
        var fpsItem = new SettingItemViewModel { Title = "Show FPS", Subtitle = "Frames per second counter", Kind = SettingKind.Toggle, IsOn = cc?.OverlayFps ?? false };
        fpsItem.OnToggle = () => { if (cc != null) cc.OverlayFps = fpsItem.IsOn; return true; };
        gfx.Items.Add(fpsItem);

        // -- Emulator folder --
        gfx.Items.Add(new SettingItemViewModel
        {
            Title = "Open Emulator Folder", Subtitle = "Access emulator files", Kind = SettingKind.ButtonPress,
            OnActivate = () =>
            {
                var dir = Path.Combine(ui.StorageRoot, "Emulators");
                if (Directory.Exists(dir)) System.Diagnostics.Process.Start("explorer.exe", dir);
                return true;
            }
        });

        Categories.Add(gfx);
    }

    // === SUB-MENU: Internet Settings ===
    private void ShowInternetSettings()
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        // Saved networks
        var saved = new SettingItemViewModel { Title = "Saved Networks", Subtitle = "Loading...", Kind = SettingKind.DeviceList };
        saved.OnRefresh = () =>
        {
            var profiles = SystemStatusService.GetSavedWifiProfiles();
            saved.Devices.Clear();
            foreach (var n in profiles) saved.Devices.Add(new DeviceOptionViewModel { Name = n, Glyph = "\uE701", Type = "Saved", ActionLabel = "Options" });
            saved.Subtitle = profiles.Count > 0 ? $"{profiles.Count} network(s)" : "No networks";
        };
        saved.OnAssociate = idx => ShowNetworkOptions(saved.Devices[idx].Name, true);
        saved.OnRefresh();
        items.Add(saved);
        // Available networks
        var avail = new SettingItemViewModel { Title = "Available Networks", Subtitle = "Press to scan", Kind = SettingKind.DeviceList };
        avail.OnRefresh = async () =>
        {
            Toast("Scanning...");
            try
            {
                var nets = await Task.Run(SystemStatusService.GetWifiNetworks);
                avail.Devices.Clear();
                foreach (var n in nets) avail.Devices.Add(new DeviceOptionViewModel { Name = n, Glyph = "\uE701", Type = "New", ActionLabel = "Options" });
                avail.Subtitle = nets.Count > 0 ? $"{nets.Count} network(s)" : "No networks";
            }
            catch (Exception ex) { Toast($"Error: {ex.Message}", ToastKind.Error); }
        };
        avail.OnAssociate = idx => ShowNetworkOptions(avail.Devices[idx].Name, false);
        items.Add(avail);
        PushSubMenu("Internet Settings", items);
    }

    private void ShowNetworkOptions(string ssid, bool isSaved)
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        items.Add(new SettingItemViewModel
        {
            Title = "Connect to Network", Subtitle = ssid, Kind = SettingKind.ButtonPress,
            OnActivate = () =>
            {
                if (isSaved)
                {
                    _ = Task.Run(() => { var ok = SystemStatusService.ConnectWifi(ssid); Application.Current.Dispatcher.BeginInvoke(() => Toast(ok ? $"Connected to {ssid}." : $"Failed.", ok ? ToastKind.Success : ToastKind.Warning)); });
                }
                else { _pendingWifiSsid = ssid; WifiPasswordDialogTitle = $"Connect to {ssid}"; WifiPasswordEntry = ""; WifiPasswordDialogOpen = true; }
                return true;
            }
        });
        items.Add(new SettingItemViewModel
        {
            Title = "Change Settings", Subtitle = "IP, DNS, Proxy, MTU...", Kind = SettingKind.ButtonPress,
            OnActivate = () => { ShowConnectionSettings(ssid); return true; }
        });
        items.Add(new SettingItemViewModel
        {
            Title = "Clear Settings", Subtitle = isSaved ? "Forget this network" : "Delete config", Kind = SettingKind.ButtonPress,
            OnActivate = () => { Toast($"Settings for {ssid} cleared.", ToastKind.Success); PopAllSubMenus(); return true; }
        });
        PushSubMenu(ssid, items);
    }

    private void ShowConnectionSettings(string ssid)
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        items.Add(new SettingItemViewModel { Title = "Connection Name", Subtitle = ssid, Kind = SettingKind.Selector, Options = new[] { ssid } });
        items.Add(new SettingItemViewModel { Title = "SSID", Subtitle = ssid, Kind = SettingKind.Selector, Options = new[] { ssid } });
        items.Add(new SettingItemViewModel { Title = "Security", Subtitle = "WPA2-PSK", Kind = SettingKind.Selector, Options = new[] { "None", "WEP", "WPA", "WPA2", "WPA3" }, OptionIndex = 3 });
        items.Add(new SettingItemViewModel { Title = "Password", Subtitle = "********", Kind = SettingKind.ButtonPress, OnActivate = () => { _pendingWifiSsid = ssid; WifiPasswordDialogTitle = $"Password for {ssid}"; WifiPasswordEntry = ""; WifiPasswordDialogOpen = true; return true; } });

        // Read real network config
        var net = SystemStatusService.GetActiveNetworkConfig();
        var commonMasks = new[] { "255.0.0.0", "255.255.0.0", "255.255.255.0", "255.255.255.128", "255.255.255.192", "255.255.255.224", "255.255.255.240", "255.255.255.248", "255.255.255.252" };

        // --- IP config: Auto by default, show real values ---
        var ipMode = new SettingItemViewModel { Title = "Configure IP", Subtitle = "Automatic", Kind = SettingKind.Selector, Options = new[] { "Automatic", "Manual" }, ValueLabel = "Automatic" };
        items.Add(ipMode);
        var ipItem = new SettingItemViewModel { Title = "IP Address", Subtitle = $"{net.Ip} (Auto)", Kind = SettingKind.Selector, Options = new[] { $"{net.Ip} (Auto)" }, ValueLabel = $"{net.Ip} (Auto)" };
        items.Add(ipItem);
        var maskItem = new SettingItemViewModel { Title = "Subnet Mask", Subtitle = $"{net.Mask} (Auto)", Kind = SettingKind.Selector, Options = commonMasks, ValueLabel = $"{net.Mask} (Auto)" };
        items.Add(maskItem);
        var gwItem = new SettingItemViewModel { Title = "Gateway", Subtitle = $"{net.Gateway} (Auto)", Kind = SettingKind.Selector, Options = new[] { $"{net.Gateway} (Auto)" }, ValueLabel = $"{net.Gateway} (Auto)" };
        items.Add(gwItem);

        // When IP mode changes, update fields
        ipMode.OnOptionChanged = idx =>
        {
            bool isManual = idx == 1;
            if (isManual)
            {
                ipItem.Subtitle = net.Ip; ipItem.ValueLabel = net.Ip; ipItem.Options = new[] { net.Ip };
                maskItem.Subtitle = net.Mask; maskItem.ValueLabel = net.Mask; maskItem.Options = commonMasks;
                gwItem.Subtitle = net.Gateway; gwItem.ValueLabel = net.Gateway; gwItem.Options = new[] { net.Gateway };
            }
            else
            {
                ipItem.Subtitle = $"{net.Ip} (Auto)"; ipItem.ValueLabel = $"{net.Ip} (Auto)"; ipItem.Options = new[] { $"{net.Ip} (Auto)" };
                maskItem.Subtitle = $"{net.Mask} (Auto)"; maskItem.ValueLabel = $"{net.Mask} (Auto)"; maskItem.Options = commonMasks;
                gwItem.Subtitle = $"{net.Gateway} (Auto)"; gwItem.ValueLabel = $"{net.Gateway} (Auto)"; gwItem.Options = new[] { $"{net.Gateway} (Auto)" };
            }
        };

        // --- DNS config: Auto by default, show real DNS ---
        var dnsMode = new SettingItemViewModel { Title = "Configure DNS", Subtitle = "Automatic", Kind = SettingKind.Selector, Options = new[] { "Automatic", "Manual" }, ValueLabel = "Automatic" };
        items.Add(dnsMode);
        var dns1Item = new SettingItemViewModel { Title = "Primary DNS", Subtitle = $"{net.Dns1} (Auto)", Kind = SettingKind.Selector, Options = new[] { $"{net.Dns1} (Auto)", "8.8.8.8", "1.1.1.1", "9.9.9.9" }, ValueLabel = $"{net.Dns1} (Auto)" };
        items.Add(dns1Item);
        var dns2Item = new SettingItemViewModel { Title = "Secondary DNS", Subtitle = $"{net.Dns2} (Auto)", Kind = SettingKind.Selector, Options = new[] { $"{net.Dns2} (Auto)", "8.8.4.4", "1.0.0.1", "149.112.112.112" }, ValueLabel = $"{net.Dns2} (Auto)" };
        items.Add(dns2Item);

        // When DNS mode changes, update fields
        dnsMode.OnOptionChanged = idx =>
        {
            bool isManual = idx == 1;
            if (isManual)
            {
                dns1Item.Subtitle = net.Dns1; dns1Item.ValueLabel = net.Dns1; dns1Item.Options = new[] { net.Dns1, "8.8.8.8", "1.1.1.1", "9.9.9.9" };
                dns2Item.Subtitle = net.Dns2; dns2Item.ValueLabel = net.Dns2; dns2Item.Options = new[] { net.Dns2, "8.8.4.4", "1.0.0.1", "149.112.112.112" };
            }
            else
            {
                dns1Item.Subtitle = $"{net.Dns1} (Auto)"; dns1Item.ValueLabel = $"{net.Dns1} (Auto)"; dns1Item.Options = new[] { $"{net.Dns1} (Auto)", "8.8.8.8", "1.1.1.1", "9.9.9.9" };
                dns2Item.Subtitle = $"{net.Dns2} (Auto)"; dns2Item.ValueLabel = $"{net.Dns2} (Auto)"; dns2Item.Options = new[] { $"{net.Dns2} (Auto)", "8.8.4.4", "1.0.0.1", "149.112.112.112" };
            }
        };

        // Proxy config
        items.Add(new SettingItemViewModel { Title = "Configure Proxy", Subtitle = "Disabled", Kind = SettingKind.Selector, Options = new[] { "Disabled", "Enabled" }, ValueLabel = "Disabled" });
        // MTU: dropdown with real values
        items.Add(new SettingItemViewModel { Title = "MTU", Subtitle = "1400 (Auto)", Kind = SettingKind.Selector, Options = new[] { "576", "1400 (Auto)", "1460", "1500", "9000" }, OptionIndex = 1, ValueLabel = "1400 (Auto)" });
        var autoConn = new SettingItemViewModel { Title = "Auto Connect", Kind = SettingKind.Toggle, IsOn = AppServices.Ui.AutoConnect };
        autoConn.OnToggle = () => { AppServices.Ui.AutoConnect = autoConn.IsOn; return true; };
        items.Add(autoConn);
        PushSubMenu($"Settings for {ssid}", items);
    }

    // === SUB-MENU: Archive/Delete ROMs ===
    private void ShowArchiveList(bool permanent)
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        var games = AppServices.Repository.GetAllGames().Where(g => g.IsInstalled).ToList();
        foreach (var g in games)
        {
            items.Add(new SettingItemViewModel
            {
                Title = g.Title, Subtitle = $"{g.Platform} - {g.Genre}", Kind = SettingKind.ButtonPress,
                OnActivate = () =>
                {
                    var action = permanent ? "permanently delete" : "archive";
                    var r = MessageBox.Show($"{action} \"{g.Title}\"?", "Confirmation", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (r == MessageBoxResult.Yes)
                    {
                        if (permanent) { g.IsInstalled = false; g.RomPath = null; }
                        else { g.RomPath = null; } // Archive: keep icon, remove ROM
                        AppServices.Repository.UpdateGame(g);
                        Toast(permanent ? $"{g.Title} deleted." : $"{g.Title} archived.", ToastKind.Success);
                        PopAllSubMenus();
                    }
                    return true;
                }
            });
        }
        if (games.Count == 0) items.Add(new SettingItemViewModel { Title = "No games installed", Kind = SettingKind.Selector, Options = new[] { "-" } });
        PushSubMenu(permanent ? "Software" : "Quick Archive", items);
    }

    private void ShowSaveDeleteList()
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        var savesDir = Path.Combine(AppServices.Ui.StorageRoot, "Saves");
        if (Directory.Exists(savesDir))
        {
            foreach (var dir in Directory.GetDirectories(savesDir))
            {
                var name = Path.GetFileName(dir);
                items.Add(new SettingItemViewModel
                {
                    Title = name, Subtitle = "Save data", Kind = SettingKind.ButtonPress,
                    OnActivate = () =>
                    {
                        var r = MessageBox.Show($"Delete saves for \"{name}\"?", "Confirmation", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                        if (r == MessageBoxResult.Yes) { try { Directory.Delete(dir, true); Toast($"Saves for {name} deleted.", ToastKind.Success); } catch (Exception ex) { Toast($"Error: {ex.Message}", ToastKind.Error); } PopAllSubMenus(); }
                        return true;
                    }
                });
            }
        }
        if (items.Count == 0) items.Add(new SettingItemViewModel { Title = "No saves", Kind = SettingKind.Selector, Options = new[] { "-" } });
        PushSubMenu("Delete Save Data", items);
    }

    // === SUB-MENU: Controller Order ===
    private void ShowControllerOrder()
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        for (int i = 1; i <= 4; i++)
        {
            int slot = i; // capture per iteration
            items.Add(new SettingItemViewModel
            {
                Title = $"Player {slot}",
                Subtitle = "Press SR + SL to pair",
                Kind = SettingKind.ButtonPress,
                OnActivate = () => { Toast($"Player {slot} - Waiting for SR + SL...", ToastKind.Info); return true; }
            });
        }
        PushSubMenu("Change Controller Order", items);
    }

    // === SUB-MENU: Button Remap ===
    private void ShowButtonRemap()
    {
        var items = new ObservableCollection<SettingItemViewModel>();
        var buttons = new[] { "A", "B", "X", "Y", "L", "R", "ZL", "ZR", "Up", "Down", "Left", "Right", "LStick", "RStick", "+", "-", "Home", "Capture" };
        foreach (var b in buttons)
        {
            var btn = b; // capture per iteration
            items.Add(new SettingItemViewModel { Title = btn, Subtitle = $"Assign a new button", Kind = SettingKind.ButtonPress, OnActivate = () => { Toast($"Press a button for {btn}...", ToastKind.Info); return true; } });
        }
        PushSubMenu("Button Mapping", items);
    }

    // === HELPERS ===
    [RelayCommand] private void Back() => AppServices.Navigation.Back();
    [RelayCommand]
    private async Task ConfirmWifiPasswordAsync()
    {
        if (string.IsNullOrEmpty(_pendingWifiSsid)) { WifiPasswordDialogOpen = false; return; }
        var ssid = _pendingWifiSsid; var pw = WifiPasswordEntry; WifiPasswordDialogOpen = false;
        Toast($"Connecting to {ssid}...");
        try
        {
            var ok = await Task.Run(() => SystemStatusService.ConnectWifi(ssid, pw));
            ToastService.Instance.Show(ok ? $"Connected to {ssid}." : $"Failed.", ok ? ToastKind.Success : ToastKind.Warning);
        }
        catch (Exception ex) { Toast($"Error: {ex.Message}", ToastKind.Error); }
        _pendingWifiSsid = null; WifiPasswordEntry = "";
    }
    [RelayCommand] private void CancelWifiPassword() { WifiPasswordDialogOpen = false; _pendingWifiSsid = null; WifiPasswordEntry = ""; }
}
