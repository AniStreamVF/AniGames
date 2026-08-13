using System.Windows.Input;
using System.Windows.Media;
using AniGames.App.Services;
using AniGames.Core.Models;

namespace AniGames.App.ViewModels;

/// <summary>
/// Élément du bandeau d'accueil façon console : soit une application
/// (Bibliothèque, Shop…) soit un jeu.
/// </summary>
public sealed class HomeTileViewModel
{
    public bool IsApp { get; }
    public string Glyph { get; }
    public string Label { get; }
    public string SubLabel { get; }

    /// <summary>Section visée si c'est une application.</summary>
    public AppSection? Section { get; }

    public GameCardViewModel? Game { get; }

    public ImageSource? Cover => Game?.Cover;
    public string PlatformShort => Game?.PlatformShort ?? string.Empty;
    public string PlatformColor => Game?.PlatformColor ?? "#333333";
    public string Genre => Game?.Genre ?? string.Empty;
    public string TimePlayed => Game?.TimePlayed ?? string.Empty;
    public string RatingText => Game?.RatingText ?? string.Empty;
    public bool HasProgress => Game?.HasProgress ?? false;
    public double Progress => Game?.Progress ?? 0;
    public string ProgressText => Game?.ProgressText ?? string.Empty;

    public ICommand? Command { get; init; }
    public ICommand? SelectCommand { get; init; }

    private HomeTileViewModel(bool isApp, string glyph, string label, string subLabel,
                              AppSection? section, GameCardViewModel? game)
    {
        IsApp = isApp;
        Glyph = glyph;
        Label = label;
        SubLabel = subLabel;
        Section = section;
        Game = game;
    }

    public static HomeTileViewModel ForApp(string glyph, string label, string subLabel,
                                           AppSection section, ICommand? open, ICommand? select) =>
        new(true, glyph, label, subLabel, section, null) { Command = open, SelectCommand = select };

    public static HomeTileViewModel ForGame(GameCardViewModel game, ICommand? open, ICommand? select) =>
        new(false, string.Empty, game.Title, game.Platform, null, game) { Command = open, SelectCommand = select };
}