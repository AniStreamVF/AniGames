using System.Collections.ObjectModel;
using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>
/// Écran de création de compte : choisir un avatar et un pseudo,
/// puis persistés dans la BDD (PlayerProfile) avant d'entrer dans l'OS.
/// </summary>
public sealed partial class AccountSetupViewModel : ObservableObject
{
    [ObservableProperty]
    private string displayName = string.Empty;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private AvatarOptionViewModel? selectedAvatar;

    public ObservableCollection<AvatarOptionViewModel> Avatars { get; } = new();

    public AccountSetupViewModel()
    {
        var options = new (string Glyph, string Color)[]
        {
            ("\uE77B", "#FFFFFF"),
            ("\uE77B", "#FFD166"),
            ("\uE7F3", "#6C8CFF"),
            ("\uE8E8", "#7BC67E"),
            ("\uE76B", "#B0B0B8"),
            ("\uE90B", "#FF8A65"),
            ("\uE7BF", "#C792EA"),
            ("\uE8F4", "#57B8C9"),
        };

        foreach (var (glyph, color) in options)
            Avatars.Add(new AvatarOptionViewModel(glyph, color, SelectAvatar));

        SelectAvatar(Avatars[0]);
    }

    private void SelectAvatar(AvatarOptionViewModel avatar)
    {
        foreach (var a in Avatars)
            a.IsSelected = ReferenceEquals(a, avatar);
        SelectedAvatar = avatar;
    }

    [RelayCommand]
    private void Create()
    {
        var name = DisplayName.Trim();
        if (name.Length < 2)
        {
            ErrorMessage = "Choose a username of at least 2 characters.";
            return;
        }

        ErrorMessage = string.Empty;

        var profile = new PlayerProfile
        {
            DisplayName = name,
            AvatarGlyph = SelectedAvatar?.Glyph ?? "\uE77B",
            AvatarColor = SelectedAvatar?.Color ?? "#FFFFFF",
            Tagline = "New Player",
            Level = 1,
            Xp = 0,
            XpTarget = 100,
        };

        AppServices.Repository.SaveProfile(profile);
        ToastService.Instance.Success("Account created", $"Welcome, {name}!");

        AppServices.Navigation.Navigate(AppSection.Accueil);
    }
}

public sealed partial class AvatarOptionViewModel : ObservableObject
{
    public string Glyph { get; }
    public string Color { get; }

    [ObservableProperty]
    private bool isSelected;

    public IRelayCommand SelectCommand { get; }

    private readonly Action<AvatarOptionViewModel> _onSelect;

    public AvatarOptionViewModel(string glyph, string color, Action<AvatarOptionViewModel> onSelect)
    {
        Glyph = glyph;
        Color = color;
        _onSelect = onSelect;
        SelectCommand = new RelayCommand(() => _onSelect(this));
    }
}
