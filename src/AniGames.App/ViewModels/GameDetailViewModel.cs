using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public sealed partial class GameDetailViewModel : ObservableObject
{
    public Game Game { get; }
    public GameCardViewModel Card { get; }

    public string Title => Game.Title;
    public string Subtitle => Game.Subtitle ?? string.Empty;
    public string Platform => PlatformCatalog.GetDisplayName(Game.Platform);
    public string PlatformShort => PlatformCatalog.GetShortCode(Game.Platform);
    public string PlatformColor => PlatformCatalog.GetBadgeColor(Game.Platform);
    public string Genre => Game.Genre;
    public string ReleaseYear => Game.ReleaseYear > 0 ? Game.ReleaseYear.ToString() : "N/A";
    public string TimePlayed => Game.TimePlayedLabel;
    public string Sessions => Game.Sessions > 1 ? $"{Game.Sessions} sessions" : $"{Game.Sessions} session";
    public string LastPlayed => $"Last session: {Game.LastPlayedLabel}";
    public string Description => string.IsNullOrWhiteSpace(Game.Description)
        ? "No description available."
        : Game.Description;
    public string ProgressText => $"{(int)Game.Progress} %";
    public double Progress => Game.Progress / 100.0;
    public string Rating => Game.Rating > 0 ? Game.Rating.ToString("0.0") : "N/A";
    public string RatingStars => new string('\u2605', (int)Math.Round(Game.Rating));

    public bool HasCoverImage => !string.IsNullOrEmpty(Game.CoverUrl);
    public BitmapImage? CoverImage { get; private set; }

    public string AchievementsScore
    {
        get
        {
            var total = Game.Achievements.Count;
            var unlocked = Game.Achievements.Count(a => a.IsUnlocked);
            return $"{unlocked} / {total}";
        }
    }

    public bool IsFavorite => Game.IsFavorite;
    public bool IsInstalled => Game.IsInstalled;

    public ObservableCollection<Achievement> Achievements { get; } = new();

    private readonly NavigationService _nav;

    public GameDetailViewModel(Game game)
    {
        Game = game;
        Card = new GameCardViewModel(game);
        _nav = AppServices.Navigation;

        foreach (var a in game.Achievements.OrderByDescending(a => a.IsUnlocked).ThenBy(a => a.Points))
            Achievements.Add(a);

        // Charger l'image de la jaquette si disponible
        LoadCoverImage();
    }

    private async void LoadCoverImage()
    {
        // PRIORITÉ: Utiliser ArtworkService.GetCover qui gère maintenant les URLs HTTP/HTTPS
        // Cela permet de charger les vraies images depuis multiples sources
        var coverSource = !string.IsNullOrEmpty(Game.CoverUrl) && !Game.CoverUrl.Contains("placeholder.com")
            ? Game.CoverUrl
            : Game.CoverColor;

        try
        {
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                CoverImage = ArtworkService.GetCover(coverSource, Game.Title) as BitmapImage;
                OnPropertyChanged(nameof(CoverImage));
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[COVER] Erreur chargement image: {ex.Message}");
            CoverImage = ArtworkService.GetCover(Game.CoverColor, Game.Title) as BitmapImage;
            OnPropertyChanged(nameof(CoverImage));
        }
    }

    [RelayCommand]
    private void Play() => _nav.LaunchGame(Game);

    [RelayCommand]
    private void Resume() => _nav.LaunchGame(Game);

    [RelayCommand]
    private void ToggleFavorite()
    {
        Game.IsFavorite = !Game.IsFavorite;
        AppServices.Repository.UpdateGame(Game);
        OnPropertyChanged(nameof(IsFavorite));
        ToastService.Instance.Success(Game.IsFavorite ? "Added to favorites" : "Removed from favorites", Game.Title);
    }

    [RelayCommand]
    private void Install()
    {
        if (Game.IsInstalled)
        {
            ToastService.Instance.Info("Already installed", $"{Game.Title} is already installed.");
            return;
        }

        if (Game.Platform == GamePlatform.WiiU || Game.Platform == GamePlatform.Switch)
        {
            // Rediriger vers le Shop pour les plateformes supportées
            ToastService.Instance.Info("Download", $"Go to the Shop to download {Game.Title}.");
            AppServices.Navigation.Navigate(AppSection.Shop);
        }
        else
        {
            // Pas de source de téléchargement : diriger l'utilisateur vers le dossier ROMs
            var romsFolder = Path.Combine(AppServices.Ui.StorageRoot, "ROMs", PlatformCatalog.GetDisplayName(Game.Platform));
            ToastService.Instance.Info("Manual Installation",
                $"Place the ROM for {Game.Title} in \"{romsFolder}\" then run a scan from Settings.");
        }
    }

    [RelayCommand]
    private void ShowStats()
    {
        ToastService.Instance.Info("Statistics", $"{TimePlayed} played, {Sessions}.");
    }

    [RelayCommand]
    private void ShowAchievements()
    {
        if (Game.Achievements.Count == 0)
            ToastService.Instance.Info("Achievements", "No achievements for this game yet.");
    }

    [RelayCommand]
    private void GameSettings()
    {
        ToastService.Instance.Info("Game Settings", "Game-specific settings (coming soon).");
    }

    [RelayCommand]
    private void Back() => _nav.Back();
}