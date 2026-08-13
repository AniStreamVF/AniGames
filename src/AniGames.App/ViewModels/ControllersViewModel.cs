using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using AniGames.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>
/// Gestion des manettes façon Switch : association joueur ↔ manette,
/// niveau de batterie réel (XInput), vibration réelle pour la retrouver.
/// </summary>
public sealed partial class ControllersViewModel : ObservableObject
{
    public ObservableCollection<PlayerSlotViewModel> Players { get; } = new();
    public ObservableCollection<ControllerViewModel> Controllers { get; } = new();

    [ObservableProperty]
    private bool scanning;

    public string Title => "MANETTES";

    private readonly DispatcherTimer _poll;
    private bool _hadPhysical;

    public ControllersViewModel()
    {
        for (int i = 1; i <= 8; i++)
            Players.Add(new PlayerSlotViewModel(i));

        // Surveille en continu les manettes physiquement branchées (XInput).
        _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _poll.Tick += (s, e) => SyncPhysical();
        _poll.Start();
        SyncPhysical();
    }

    /// <summary>
    /// Fait apparaître / disparaître la manette physique branchée en USB ou
    /// en sans fil (détection réelle XInput, pas une maquette).
    /// </summary>
    private void SyncPhysical()
    {
        var connected = AppServices.Input.IsGamepadConnected;
        var existing = Controllers.FirstOrDefault(c => c.IsPhysical);

        if (connected && existing is null)
        {
            var pad = new ControllerViewModel
            {
                Name = "Manette PC (XInput)",
                Glyph = "\uE7FC",
                BatteryPercent = AppServices.Input.GamepadBatteryPercent(),
                IsConnected = true,
                IsPhysical = true,
            };
            Controllers.Add(pad);
            AssignFirstFree(pad);
            if (_hadPhysical)
                ToastService.Instance.Success("Controller detected", $"{pad.Name} connected.");
            _hadPhysical = true;
        }
        else if (connected && existing is not null)
        {
            existing.BatteryPercent = AppServices.Input.GamepadBatteryPercent();
            if (existing.IsConnected && existing != Players[0].Controller)
                AssignFirstFree(existing);
        }
        else if (!connected && existing is not null)
        {
            foreach (var p in Players)
                p.Unassign(existing);
            Controllers.Remove(existing);
            _hadPhysical = false;
            ToastService.Instance.Info("Controllers", "Controller disconnected.");
        }
    }

    /// <summary>Associe la manette au premier joueur sans contrôleur.</summary>
    private void AssignFirstFree(ControllerViewModel c)
        => Players.FirstOrDefault(p => p.Controller is null)?.Assign(c);

    [RelayCommand]
    private void Vibrate(ControllerViewModel controller)
    {
        if (AppServices.Input.TryVibrate(280))
        {
            ToastService.Instance.Success("Controller vibrated", $"{controller.Name} vibrated.");
            return;
        }

        // Pas de manette réelle : flash visuel sur la fiche.
        controller.Flash();
        ToastService.Instance.Info("Simulated vibration", "No physical controller connected.");
    }

    [RelayCommand]
    private async Task Scan()
    {
        if (Scanning) return;
        Scanning = true;
        ToastService.Instance.Info("Search", "Searching for controllers (USB / Bluetooth)...");

        try
        {
            // Laisse à Windows le temps d'exposer une manette qui vient d'être branchée.
            await Task.Delay(2000);
            SyncPhysical();
            var physical = AppServices.Input.IsGamepadConnected;
            ToastService.Instance.Show(physical
                    ? "PC controller detected (XInput) — ready to play."
                    : "No controller connected. Connect one (USB or Bluetooth) and try again.",
                physical ? ToastKind.Success : ToastKind.Info);

            // Enrichissement Bluetooth réel : périphériques liés aux manettes.
            try
            {
                var devices = await Task.Run(SystemStatusService.GetBluetoothDevices);
                var pads = devices
                    .Where(n => n.ToLowerInvariant().Contains("controll")
                                || n.ToLowerInvariant().Contains("gamepad")
                                || n.ToLowerInvariant().Contains("manette")
                                || n.ToLowerInvariant().Contains("xbox")
                                || n.ToLowerInvariant().Contains("joy"))
                    .ToList();
                if (pads.Count > 0)
                    ToastService.Instance.Info("Bluetooth",
                        "Paired controllers: " + string.Join(" · ", pads));
            }
            catch
            {
                // Bluetooth indisponible : la détection XInput reste fonctionnelle.
            }
        }
        finally
        {
            Scanning = false;
        }
    }

    /// <summary>
    /// Associe manuellement la manette à un joueur : cliquer un joueur vide
    /// lui attribue la première manette libre ; cliquer un joueur occupé le libère.
    /// </summary>
    [RelayCommand]
    private void AssignPlayer(PlayerSlotViewModel slot)
    {
        if (slot.Controller is { IsConnected: true })
        {
            slot.Unassign(slot.Controller);
            ToastService.Instance.Info("Controllers", $"Player {slot.Number} released.");
            return;
        }

        var free = Controllers.FirstOrDefault(
            x => x.IsConnected && !Players.Any(p => ReferenceEquals(p.Controller, x)));
        if (free is null)
        {
            ToastService.Instance.Info("Controllers", "No controller available to assign.");
            return;
        }

        slot.Assign(free);
        ToastService.Instance.Success("Controllers", $"Controller assigned to Player {slot.Number}.");
    }

    [RelayCommand]
    private void ToggleConnection(ControllerViewModel controller)
    {
        // Une manette physique ne peut pas être déconnectée logiciellement :
        // la bascule factice désynchronisait l'UI de l'état XInput réel.
        if (controller.IsPhysical)
        {
            ToastService.Instance.Info("Controllers",
                "A physical controller can only be disconnected by unplugging or turning it off.");
            return;
        }

        controller.IsConnected = !controller.IsConnected;
        if (!controller.IsConnected)
            foreach (var p in Players)
                p.Unassign(controller);
        ToastService.Instance.Info("Controllers", controller.IsConnected
            ? $"{controller.Name} reconnected."
            : $"{controller.Name} disconnected.");
    }

    [RelayCommand]
    private void Back() => AppServices.Navigation.Back();
}

public sealed partial class PlayerSlotViewModel : ObservableObject
{
    public int Number { get; }
    public string Label => $"Joueur {Number}";

    [ObservableProperty]
    private ControllerViewModel? controller;

    public PlayerSlotViewModel(int number) => Number = number;

    public void Assign(ControllerViewModel c) => Controller = c;

    public void Unassign(ControllerViewModel c)
    {
        if (ReferenceEquals(Controller, c))
            Controller = null;
    }
}

public sealed partial class ControllerViewModel : ObservableObject
{
    public required string Name { get; init; }
    public required string Glyph { get; init; }

    /// <summary>Manette physique détectée (XInput).</summary>
    public bool IsPhysical { get; init; }

    [ObservableProperty]
    private int batteryPercent;

    /// <summary>Le libellé batterie suit le niveau réel à chaque rafraîchissement.</summary>
    partial void OnBatteryPercentChanged(int value) => OnPropertyChanged(nameof(BatteryCaption));

    [ObservableProperty]
    private bool isConnected = true;

    [ObservableProperty]
    private bool isFlashing;

    public string BatteryCaption => $"{BatteryPercent} %";

    public void Flash()
    {
        var ticks = 0;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        timer.Tick += (s, e) =>
        {
            IsFlashing = (ticks++ % 2) == 0;
            if (ticks >= 8)
            {
                timer.Stop();
                IsFlashing = false;
            }
        };
        timer.Start();
    }
}