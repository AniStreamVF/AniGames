using System.Collections.ObjectModel;
using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public sealed class LibraryFilterViewModel : ObservableObject
{
    public required string Label { get; init; }
    public required LibraryFilter Kind { get; init; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public enum LibraryFilter { Tous, Favoris, Recents, Installes, Ajouter }

public sealed partial class LibraryViewModel : ObservableObject
{
    public ObservableCollection<LibraryFilterViewModel> Filters { get; } = new();
    public ObservableCollection<GameCardViewModel> Games { get; } = new();

    [ObservableProperty]
    private LibraryFilterViewModel? activeFilter;

    public LibraryViewModel()
    {
        Filters.Add(new LibraryFilterViewModel { Label = "TOUS", Kind = LibraryFilter.Tous });
        Filters.Add(new LibraryFilterViewModel { Label = "FAVORIS", Kind = LibraryFilter.Favoris });
        Filters.Add(new LibraryFilterViewModel { Label = "RÉCEMMENT JOUÉS", Kind = LibraryFilter.Recents });
        Filters.Add(new LibraryFilterViewModel { Label = "INSTALLÉS", Kind = LibraryFilter.Installes });
        Filters.Add(new LibraryFilterViewModel { Label = "+ AJOUTER UN JEU", Kind = LibraryFilter.Ajouter });

        ActiveFilter = Filters[0];
        ApplyFilter();
    }

    public string LibraryTitle => "Library";

    partial void OnActiveFilterChanged(LibraryFilterViewModel? value)
    {
        foreach (var f in Filters)
            f.IsSelected = f == value;
        Rebuild();
        AppServices.Focus.RequestRebuild();
    }

    [RelayCommand]
    private void SelectFilter(LibraryFilterViewModel filter)
    {
        if (filter.Kind == LibraryFilter.Ajouter)
        {
            ToastService.Instance.Info("Add Game",
                "In the final version, import ROMs from your emulators.");
            return;
        }
        ActiveFilter = filter;
        AppServices.Focus.RequestRebuild();
    }

    [RelayCommand]
    private void NavigateToSecret() => AppServices.Navigation.Navigate(AppSection.Accueil);

    [RelayCommand]
    private void AddGame() => SelectFilter(Filters.Last());

    [RelayCommand]
    private void OpenGame(GameCardViewModel? card)
    {
        if (card?.Game == null) return;
        if (card.InLibrary)
            AppServices.Navigation.LaunchGame(card.Game);
        else
            ToastService.Instance.Warning("Coming soon", $"\"{card.Title}\" is not yet in your library.");
    }

    private void ApplyFilter() => Rebuild();

    /// <summary>Recharge la grille depuis la BDD (appelé aussi après un scan de ROMs).</summary>
    public void Rebuild()
    {
        Games.Clear();
        var all = AppServices.Repository.GetAllGames();
        IEnumerable<Game> filtered;

        switch (ActiveFilter?.Kind)
        {
            case LibraryFilter.Favoris:
                filtered = all.Where(g => g.IsFavorite);
                break;
            case LibraryFilter.Recents:
                filtered = all.Where(g => g.LastPlayed.HasValue).OrderByDescending(g => g.LastPlayed);
                break;
            case LibraryFilter.Installes:
                filtered = all.Where(g => g.IsInstalled);
                break;
            default:
                filtered = all.Where(g => g.InLibrary);
                break;
        }

        foreach (var g in filtered)
            Games.Add(new GameCardViewModel(g));
    }
}