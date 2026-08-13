using System.Windows;
using System.Windows.Controls;
using AniGames.App.Services;
using AniGames.App.ViewModels;

namespace AniGames.App.Views;

public partial class LibraryView : UserControl
{
    private readonly GamepadInputService _input = AppServices.Input;

    public LibraryView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        GamepadHintsService.Instance.Set(
            GamepadHints.A("Launch"),
            GamepadHints.B("Home"),
            GamepadHints.LB("Prev. Filter"),
            GamepadHints.RB("Next Filter"));

        _input.OnLeftBumper += OnPrevFilter;
        _input.OnRightBumper += OnNextFilter;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _input.OnLeftBumper -= OnPrevFilter;
        _input.OnRightBumper -= OnNextFilter;
    }

    private void OnPrevFilter() => CycleFilter(-1);
    private void OnNextFilter() => CycleFilter(+1);

    private void CycleFilter(int delta)
    {
        if (DataContext is not LibraryViewModel vm) return;
        var count = vm.Filters.Count;
        if (count == 0) return;
        var current = vm.ActiveFilter;
        var idx = current == null ? 0 : Math.Max(0, vm.Filters.IndexOf(current));
        idx = (idx + delta + count) % count;
        vm.SelectFilterCommand.Execute(vm.Filters[idx]);
    }
}