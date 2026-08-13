using AniGames.Core.Models;
using AniGames.App.Services;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>
/// Présentation d'un jeu dans les grilles / frises : covers réelles uniquement.
/// </summary>
public sealed partial class GameCardViewModel : ObservableObject
{
    public Game Game { get; }

    [ObservableProperty]
    private ImageSource? cover;

    partial void OnCoverChanged(ImageSource? value) { }

    public void SetCoverUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url.Contains("placeholder.com"))
            return;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(url);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 400;
            bmp.EndInit();
            bmp.Freeze();
            Cover = bmp;
        }
        catch
        {
            Cover = null;
        }
    }

    public void SetCoverImage(ImageSource? image)
    {
        if (image != null)
            Cover = image;
    }
    
    public string Title => Game.Title;
    public string Platform => PlatformCatalog.GetDisplayName(Game.Platform);
    public string PlatformShort => PlatformCatalog.GetShortCode(Game.Platform);
    public string PlatformColor => PlatformCatalog.GetBadgeColor(Game.Platform);
    public string Genre => Game.Genre;
    public string TimePlayed => Game.TimePlayedLabel;
    public string Sessions => Game.Sessions > 1 ? $"{Game.Sessions} sessions" : $"{Game.Sessions} session";
    public string LastPlayed => Game.LastPlayedLabel;
    public string PriceLabel => Game.Price <= 0 ? "GRATUIT" : Game.Price.ToString("0.00") + " \u00A0\u20AC";
    public string ProgressText => $"{(int)Game.Progress} %";
    public double Progress => Game.Progress / 100.0;
    public bool HasProgress => Game.Progress > 0;
    public string RatingText => Game.Rating > 0 ? Game.Rating.ToString("0.0") : string.Empty;
    public bool ShowRating => Game.Rating > 0;
    public bool ShowPrice => !Game.InLibrary;
    public bool IsInstalled => Game.IsInstalled;
    public bool InLibrary => Game.InLibrary;
    public bool ShowDownloadOverlay => !Game.IsInstalled && !Game.InLibrary;

    public Action<GameCardViewModel>? DownloadRequested { get; set; }

    [RelayCommand]
    private void Download()
    {
        DownloadRequested?.Invoke(this);
        System.Diagnostics.Debug.WriteLine($"[GAMECARD] Téléchargement demandé pour: {Game.Title}");
    }

    [ObservableProperty]
    private bool isFocused;

    private bool _isFavorite;
    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            if (SetProperty(ref _isFavorite, value))
            {
                Game.IsFavorite = value;
                // Persistance réelle : le favori survit au redémarrage.
                AppServices.Repository.UpdateGame(Game);
            }
        }
    }

    public void ToggleFavorite() => IsFavorite = !IsFavorite;

    public GameCardViewModel(Game game)
    {
        Game = game;
        _isFavorite = game.IsFavorite;
        Cover = LoadInitialCover();
    }

    private ImageSource? LoadInitialCover()
    {
        // PRIORITÉ 1: URL de couverture réelle (HTTP ou fichier local)
        var coverSource = !string.IsNullOrEmpty(Game.CoverUrl) && !Game.CoverUrl.Contains("placeholder.com")
            ? Game.CoverUrl
            : null;

        if (!string.IsNullOrEmpty(coverSource))
        {
            try
            {
                var img = ArtworkService.GetCover(coverSource, Game.Title);
                System.Diagnostics.Debug.WriteLine($"[GAMECARD] Cover chargée pour {Game.Title}: {coverSource}");
                return img;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GAMECARD] Erreur chargement cover {Game.Title}: {ex.Message}");
            }
        }

        // PRIORITÉ 2: Fallback sur la couleur de la plateforme avec le titre
        if (!string.IsNullOrEmpty(Game.CoverColor))
        {
            try
            {
                return ArtworkService.GetCover(Game.CoverColor, Game.Title);
            }
            catch { }
        }

        System.Diagnostics.Debug.WriteLine($"[GAMECARD] Pas de cover pour {Game.Title}");
        return null;
    }
}