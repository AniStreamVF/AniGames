using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using AniGames.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public sealed partial class QuickSettingsViewModel : ObservableObject
{
    public ObservableCollection<QuickTileViewModel> Tiles { get; } = new();

    /// <summary>Luminosité partagée (overlay réel sur la fenêtre).</summary>
    public double Brightness
    {
        get => AppServices.Ui.Brightness;
        set => AppServices.Ui.Brightness = value;
    }

    /// <summary>Volume partagé (volume maître Windows).</summary>
    public double Volume
    {
        get => AppServices.Ui.Volume;
        set => AppServices.Ui.Volume = value;
    }

    [ObservableProperty]
    private bool performanceMode = true;

    public QuickSettingsViewModel()
    {
        // Wi-Fi : toggle réel de l'adaptateur réseau
        var wifiTile = new QuickTileViewModel { Title = "Wi-Fi", Glyph = "\uE701", IsOn = SystemStatusService.GetWifiOn() };
        wifiTile.OnToggle = () =>
        {
            var next = !wifiTile.IsOn;
            if (SystemStatusService.SetWifiAdapterEnabled(next))
                wifiTile.IsOn = next;
            else
                Toast(next ? "Impossible d'activer le Wi-Fi (droits administrateur requis)" : "Impossible de couper le Wi-Fi (droits administrateur requis)", ToastKind.Warning);
        };
        Tiles.Add(wifiTile);

        // Bluetooth : ouvre les paramètres Windows (pas de toggle radio possible sans WinRT)
        var btTile = new QuickTileViewModel { Title = "Bluetooth", Glyph = "\uE702", IsOn = false };
        btTile.OnTap = () =>
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "ms-settings:bluetooth", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Toast($"Unable to open Bluetooth settings: {ex.Message}", ToastKind.Warning);
            }
        };
        Tiles.Add(btTile);

        // Mode avion : coupe réellement le Wi-Fi via l'adaptateur
        var airplaneTile = new QuickTileViewModel { Title = "Airplane Mode", Glyph = "\uE709", IsOn = false };
        airplaneTile.OnToggle = () =>
        {
            var next = !airplaneTile.IsOn;
            if (SystemStatusService.SetWifiAdapterEnabled(!next))
            {
                airplaneTile.IsOn = next;
                Toast(next ? "Airplane mode: Wi-Fi off" : "Airplane mode off: Wi-Fi re-enabled");
            }
            else
            {
                Toast("Action requires administrator privileges", ToastKind.Warning);
            }
        };
        Tiles.Add(airplaneTile);

        // Ne pas déranger : active réellement le mode silencieux des toasts
        var dndTile = new QuickTileViewModel { Title = "Do Not Disturb", Glyph = "\uE740", IsOn = false };
        dndTile.OnToggle = () =>
        {
            var next = !dndTile.IsOn;
            dndTile.IsOn = next;
            ToastService.Instance.Muted = next;
            if (!next) Toast("Notifications re-enabled");
        };
        Tiles.Add(dndTile);

        // Capture d'écran : vraie capture de la fenêtre principale
        Tiles.Add(new QuickTileViewModel
        {
            Title = "Screenshot",
            Glyph = "\uE722",
            IsOn = false,
            OnTap = () => TakeScreenshot()
        });

        // Enregistrement : honnête — non disponible
        Tiles.Add(new QuickTileViewModel
        {
            Title = "Recording",
            Glyph = "\uEA79",
            IsOn = false,
            OnTap = () => Toast("Video recording is not available in this build.", ToastKind.Info)
        });
    }

    /// <summary>Capture réelle de la fenêtre principale en PNG dans le dossier Screenshots.</summary>
    private static void TakeScreenshot()
    {
        try
        {
            var shell = AppServices.Shell;
            if (shell == null) { Toast("Window not found", ToastKind.Warning); return; }

            var screenshotsDir = Path.Combine(AppServices.Ui.StorageRoot, "Screenshots");
            Directory.CreateDirectory(screenshotsDir);
            var filePath = Path.Combine(screenshotsDir, $"screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png");

            var renderTarget = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)shell.ActualWidth, (int)shell.ActualHeight, 96, 96,
                System.Windows.Media.PixelFormats.Pbgra32);
            renderTarget.Render(shell);

            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(renderTarget));
            using var fs = new FileStream(filePath, FileMode.Create);
            encoder.Save(fs);

            Toast($"Screenshot saved: {Path.GetFileName(filePath)}", ToastKind.Success);
        }
        catch (Exception ex)
        {
            Toast($"Screenshot error: {ex.Message}", ToastKind.Error);
        }
    }

    private void AddToggle(string title, string glyph, bool isOn, Action<bool> onToggle)
    {
        var tile = new QuickTileViewModel { Title = title, Glyph = glyph, IsOn = isOn };
        tile.OnToggle = () =>
        {
            var next = !tile.IsOn;
            tile.IsOn = next;
            onToggle(next);
        };
        Tiles.Add(tile);
    }

    private static void Toast(string message, ToastKind kind = ToastKind.Info) =>
        ToastService.Instance.Show("Quick Center", kind, message);

    [RelayCommand]
    private void ActivateTile(QuickTileViewModel tile) => tile.Activate();
}

public sealed partial class QuickTileViewModel : ObservableObject
{
    public required string Title { get; init; }
    public required string Glyph { get; init; }

    private bool _isOn;
    public bool IsOn
    {
        get => _isOn;
        set => SetProperty(ref _isOn, value);
    }

    public string StateLabel => IsOn ? "On" : "Off";

    public Action? OnToggle;
    public Action? OnTap;

    public void Activate()
    {
        if (OnTap != null) { OnTap(); return; }
        if (OnToggle != null) { OnToggle(); return; }
        IsOn = !IsOn;
    }
}