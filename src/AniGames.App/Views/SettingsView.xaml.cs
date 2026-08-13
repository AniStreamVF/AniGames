using System.Windows;
using System.Windows.Controls;
using AniGames.App.Services;

namespace AniGames.App.Views;

public partial class SettingsView : UserControl
{
    private readonly GamepadInputService _input = AppServices.Input;
    private Func<bool>? _backInterceptor;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        GamepadHintsService.Instance.Set(
            GamepadHints.A("Select"),
            GamepadHints.B("Back"),
            GamepadHints.LB("Prev. Category"),
            GamepadHints.RB("Next Category"),
            GamepadHints.X("Setting"),
            GamepadHints.Y("Adjust"));

        _input.OnLeftBumper += OnPrevCategory;
        _input.OnRightBumper += OnNextCategory;

        // B ferme d'abord les sous-menus / sélecteurs ouverts, sinon navigation.
        _backInterceptor = () =>
        {
            if (DataContext is not ViewModels.SettingsViewModel vm) return false;
            if (vm.WifiPasswordDialogOpen) { vm.CancelWifiPasswordCommand.Execute(null); return true; }
            if (vm.HasSubMenu) { vm.BackFromSubMenuCommand.Execute(null); return true; }
            return false;
        };
        AppServices.BackInterceptor = _backInterceptor;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _input.OnLeftBumper -= OnPrevCategory;
        _input.OnRightBumper -= OnNextCategory;
        if (ReferenceEquals(AppServices.BackInterceptor, _backInterceptor))
            AppServices.BackInterceptor = null;
        _backInterceptor = null;
    }

    private void OnPrevCategory()
    {
        if (DataContext is ViewModels.SettingsViewModel vm && !vm.WifiPasswordDialogOpen)
            vm.SelectPreviousCategory();
    }

    private void OnNextCategory()
    {
        if (DataContext is ViewModels.SettingsViewModel vm && !vm.WifiPasswordDialogOpen)
            vm.SelectNextCategory();
    }
}