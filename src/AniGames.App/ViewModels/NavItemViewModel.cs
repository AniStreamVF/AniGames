using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AniGames.App.ViewModels;

public sealed class NavItemViewModel : ObservableObject
{
    public required AppSection Section { get; init; }
    public required string Label { get; init; }
    public required string Glyph { get; init; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}