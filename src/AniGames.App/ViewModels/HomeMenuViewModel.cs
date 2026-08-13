using System;
using System.Windows;
using AniGames.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>
/// Panneau lateral flottant style Switch (maintien Home).
/// Contient : luminosite auto, barre de luminosite, veille, extinction.
/// </summary>
public sealed partial class HomeMenuViewModel : ObservableObject
{
    [ObservableProperty] private bool _autoBrightness;
    [ObservableProperty] private double _brightness;
    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private int _batteryPercent;

    private readonly System.Windows.Threading.DispatcherTimer _clock;

    public HomeMenuViewModel()
    {
        // Sync avec UiRuntime
        var ui = AppServices.Ui;
        _autoBrightness = ui.AutoBrightness;
        _brightness = ui.Brightness;

        // Horloge
        _clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => UpdateClock();
        _clock.Start();
        UpdateClock();
        UpdateBattery();
    }

    partial void OnAutoBrightnessChanged(bool value)
    {
        AppServices.Ui.AutoBrightness = value;
    }

    partial void OnBrightnessChanged(double value)
    {
        AppServices.Ui.Brightness = value;
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        TimeText = now.ToString("HH:mm");
        DateText = now.ToString("dddd d MMMM");
        UpdateBattery();
    }

    private void UpdateBattery()
    {
        BatteryPercent = AppServices.Input.GamepadBatteryPercent();
    }

    [RelayCommand]
    private void Sleep()
    {
        AppServices.Navigation.Sleep();
    }

    [RelayCommand]
    private void PowerOff()
    {
        var result = MessageBox.Show("Voulez-vous eteindre la console ?", "Extinction",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            Application.Current.Shutdown();
        }
    }
}
