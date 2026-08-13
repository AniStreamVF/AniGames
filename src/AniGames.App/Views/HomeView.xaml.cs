using System.Windows;
using System.Windows.Controls;
using AniGames.App.Services;
using AniGames.App.ViewModels;
using AniGames.Core.Models;

namespace AniGames.App.Views;

public partial class HomeView : UserControl
{
    private readonly GamepadInputService _input = AppServices.Input;

    private static readonly AppSection[] MainSections =
    {
        AppSection.Accueil,
        AppSection.Bibliotheque,
        AppSection.Shop,
        AppSection.Parametres,
    };

    public HomeView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        GamepadHintsService.Instance.Set(
            GamepadHints.A("Play"),
            GamepadHints.B("Home"),
            GamepadHints.LB("Prev. Section"),
            GamepadHints.RB("Next Section"));

        _input.OnLeftBumper += OnPrevSection;
        _input.OnRightBumper += OnNextSection;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _input.OnLeftBumper -= OnPrevSection;
        _input.OnRightBumper -= OnNextSection;
    }

    private void OnPrevSection() => BumpSection(-1);
    private void OnNextSection() => BumpSection(+1);

    private void BumpSection(int step)
    {
        if (DataContext is not HomeViewModel vm) return;
        var current = AppServices.Navigation.Section;
        var idx = System.Array.IndexOf(MainSections, current);
        if (idx < 0) idx = 0;
        idx += step;
        if (idx >= MainSections.Length) idx = 0;
        if (idx < 0) idx = MainSections.Length - 1;
        vm.NavigateToSectionCommand.Execute(ToSectionName(MainSections[idx]));
    }

    private static string ToSectionName(AppSection section) => section switch
    {
        AppSection.Accueil => "Accueil",
        AppSection.Bibliotheque => "Bibliotheque",
        AppSection.Shop => "Shop",
        _ => "Parametres",
    };
}