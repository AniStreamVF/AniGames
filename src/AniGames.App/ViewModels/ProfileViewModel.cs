using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

/// <summary>ViewModel pour la page de profil utilisateur.</summary>
public sealed partial class ProfileViewModel : ObservableObject
{
    [ObservableProperty]
    private string username = string.Empty;
    
    [ObservableProperty]
    private string avatarColor = string.Empty;
    
    [ObservableProperty]
    private string avatarGlyph = string.Empty;
    
    [ObservableProperty]
    private int level = 1;
    
    [ObservableProperty]
    private double levelProgress = 0;
    
    [ObservableProperty]
    private string rankTitle = string.Empty;
    
    [ObservableProperty]
    private string playTimeLabel = string.Empty;
    
    [ObservableProperty]
    private int gamesPlayed = 0;
    
    [ObservableProperty]
    private int achievementsUnlocked = 0;
    
    [ObservableProperty]
    private bool isOnline = true;
    
    [ObservableProperty]
    private string status = string.Empty;
    
    [ObservableProperty]
    private string experience = "0";
    
    [ObservableProperty]
    private string experienceToNext = "100";
    
    public ProfileViewModel()
    {
        try
        {
            LoadProfile();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PROFILE] Erreur chargement: {ex.Message}");
            // Set default values if loading fails
            Username = "User";
            AvatarColor = "#6C8CFF";
            AvatarGlyph = "\uE77B";
            Level = 1;
            LevelProgress = 0;
            RankTitle = "Beginner";
            PlayTimeLabel = "0h";
            GamesPlayed = 0;
            AchievementsUnlocked = 0;
            IsOnline = true;
            Status = "Online";
            Experience = "0";
            ExperienceToNext = "100";
        }
    }
    
    public void LoadProfile()
    {
        try
        {
            var profile = AppServices.UserProfile.Profile;
            
            Username = profile.Username;
            AvatarColor = profile.AvatarColor;
            AvatarGlyph = profile.AvatarGlyph;
            Level = profile.Level;
            LevelProgress = profile.LevelProgress;
            RankTitle = profile.RankTitle;
            PlayTimeLabel = profile.PlayTimeLabel;
            GamesPlayed = profile.GamesPlayed;
            AchievementsUnlocked = profile.AchievementsUnlocked;
            IsOnline = profile.IsOnline;
            Status = profile.Status;
            Experience = profile.Experience.ToString();
            ExperienceToNext = profile.ExperienceToNextLevel.ToString();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PROFILE] Erreur LoadProfile: {ex.Message}");
            // Keep default values if loading fails
        }
    }
    
    [RelayCommand]
    private void SaveProfile()
    {
        AppServices.UserProfile.SetUsername(Username);
        AppServices.UserProfile.SetAvatarColor(AvatarColor);
        AppServices.UserProfile.SetAvatarGlyph(AvatarGlyph);
        ToastService.Instance.Success("Profile saved", "Your changes have been saved.");
    }
    
    [RelayCommand]
    private void Back()
    {
        AppServices.Navigation.Navigate(AppSection.Accueil);
    }
    
    [RelayCommand]
    private void ChangeAvatarColor(string color)
    {
        AvatarColor = color;
    }
    
    [RelayCommand]
    private void ChangeAvatarGlyph(string glyph)
    {
        AvatarGlyph = glyph;
    }
    
    [RelayCommand]
    private void ToggleOnline()
    {
        IsOnline = !IsOnline;
        Status = IsOnline ? "Online" : "Offline";
        ToastService.Instance.Info("Status changed", Status);
    }
}
