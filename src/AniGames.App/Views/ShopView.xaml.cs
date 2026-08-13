using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AniGames.App.Services;
using AniGames.App.ViewModels;

namespace AniGames.App.Views;

public partial class ShopView : UserControl
{
    private readonly GamepadInputService _input = AppServices.Input;
    private Func<bool>? _backInterceptor;

    public ShopView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ShopViewModel vm)
                vm.PropertyChanged += OnVmPropertyChanged;
        };
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShopViewModel.KeyDialogOpen))
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                AppServices.Focus.RequestRebuild();
                if (DataContext is ShopViewModel { KeyDialogOpen: true })
                {
                    // Donne le focus manette au champ de clé.
                    var layer = AppServices.Focus.CurrentLayer;
                    var node = layer?.Nodes.FirstOrDefault(n => ReferenceEquals(n.Target, KeyEntryBox));
                    if (node != null) layer?.SetCurrent(node);
                    else KeyEntryBox.Focus();
                }
            });
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        GamepadHintsService.Instance.Set(
            GamepadHints.A("Select"),
            GamepadHints.B("Back"),
            GamepadHints.X("Search"),
            GamepadHints.Y("Product Key"),
            GamepadHints.LB("Prev. Section"),
            GamepadHints.RB("Next Section"));

        _input.OnLeftBumper += OnPrevSection;
        _input.OnRightBumper += OnNextSection;
        _input.OnX += OnSearch;
        _input.OnY += OnOpenKeyDialog;

        // B ferme d'abord le dialogue de clé produit.
        _backInterceptor = () =>
        {
            if (DataContext is ShopViewModel { KeyDialogOpen: true } vm)
            {
                vm.CloseKeyDialogCommand.Execute(null);
                return true;
            }
            return false;
        };
        AppServices.BackInterceptor = _backInterceptor;

        if (DataContext is ShopViewModel svm)
            svm.PropertyChanged += OnSectionPropertyChanged;
    }

    private void OnSectionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShopViewModel.ActiveSection))
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                AppServices.Focus.RequestRebuild();
                if (DataContext is ShopViewModel { ActiveSection: ShopSection.Search } vm)
                {
                    var layer = AppServices.Focus.CurrentLayer;
                    var node = layer?.Nodes.FirstOrDefault(n => ReferenceEquals(n.Target, SearchBox));
                    if (node != null) layer?.SetCurrent(node);
                    else SearchBox.Focus();
                }
            });
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _input.OnLeftBumper -= OnPrevSection;
        _input.OnRightBumper -= OnNextSection;
        _input.OnX -= OnSearch;
        _input.OnY -= OnOpenKeyDialog;
        if (DataContext is ShopViewModel svm)
            svm.PropertyChanged -= OnSectionPropertyChanged;
        if (ReferenceEquals(AppServices.BackInterceptor, _backInterceptor))
            AppServices.BackInterceptor = null;
        _backInterceptor = null;
    }

    private void OnPrevSection() => CycleSection(-1);
    private void OnNextSection() => CycleSection(+1);

    private void CycleSection(int delta)
    {
        if (DataContext is not ShopViewModel vm) return;
        if (vm.KeyDialogOpen) return;
        vm.CycleSection(delta);
    }

    private void OnSearch()
    {
        if (DataContext is not ShopViewModel vm) return;
        if (vm.KeyDialogOpen) return;
        vm.ActiveSection = ShopSection.Search;
    }

    private void OnOpenKeyDialog()
    {
        if (DataContext is not ShopViewModel vm) return;
        if (vm.KeyDialogOpen) return;
        vm.OpenKeyDialogCommand.Execute(null);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
            () => KeyEntryBox.Focus());
    }

    private void RegionAll_Checked(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShopViewModel vm)
            vm.WiiURegionFilterIndex = 0;
    }

    private void RegionUSA_Checked(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShopViewModel vm)
            vm.WiiURegionFilterIndex = 1;
    }

    private void RegionEUR_Checked(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShopViewModel vm)
            vm.WiiURegionFilterIndex = 2;
    }

    private void RegionJPN_Checked(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShopViewModel vm)
            vm.WiiURegionFilterIndex = 3;
    }
}