using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AniGames.App.Services;
using AniGames.Core.Models;

namespace AniGames.App.ViewModels;

/// <summary>
/// Accueil : titre centré + liste des jeux récents.
/// </summary>
public sealed partial class HomeViewModel : ObservableObject
{
    public ObservableCollection<GameCardViewModel> RecentGames { get; } = new();

    [ObservableProperty]
    private string heroTitle = string.Empty;

    public HomeViewModel()
    {
        RefreshGames();
    }

    public void RefreshGames()
    {
        RecentGames.Clear();
        HeroTitle = string.Empty;

        var games = AppServices.Repository.GetAllGames();

        var toDisplay = games.Where(g => g.IsInstalled)
            .OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
            .Take(8)
            .ToList();

        foreach (var g in toDisplay)
            RecentGames.Add(new GameCardViewModel(g));

        if (toDisplay.Count > 0)
            HeroTitle = toDisplay[0].Title;
    }

    [RelayCommand]
    private void NavigateToSection(string section)
    {
        var s = section switch
        {
            "Accueil" => AppSection.Accueil,
            "Bibliotheque" => AppSection.Bibliotheque,
            "Shop" => AppSection.Shop,
            "Parametres" => AppSection.Parametres,
            "Media" => AppSection.Media,
            "Profil" => AppSection.Profil,
            "Manettes" => AppSection.Manettes,
            _ => AppSection.Accueil,
        };
        AppServices.Navigation.Navigate(s);
    }

    [RelayCommand]
    private void OpenGame(GameCardViewModel? card)
    {
        if (card?.Game == null) return;
        HeroTitle = card.Game.Title;
        AppServices.Navigation.LaunchGame(card.Game);
    }

    /// <summary>Boutons du dock sans section dédiée : action légère + toast.</summary>
    [RelayCommand]
    private void DockAction(string action)
    {
        switch (action)
        {
            case "News":
                ToastService.Instance.Info("News", "No new articles at the moment.");
                break;
            case "Controllers":
                AppServices.Navigation.Navigate(AppSection.Manettes);
                break;
            case "Mii":
                AppServices.Navigation.Navigate(AppSection.Profil);
                break;
            case "Sleep":
                ToastService.Instance.Info("Mise en veille", "La console retourne au sommeil…");
                AppServices.Navigation.Sleep();
                break;
        }
    }
}