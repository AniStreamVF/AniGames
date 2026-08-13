using AniGames.Core.Models;
using System.IO;
using System.Text.Json;

namespace AniGames.App.Services;

/// <summary>Service de gestion du profil utilisateur.</summary>
public sealed class UserProfileService
{
    private static readonly string ProfilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AniGames", "profile.json");
    
    private UserProfile _profile = new();
    
    public UserProfile Profile => _profile;
    
    public UserProfileService()
    {
        LoadProfile();
    }
    
    public void LoadProfile()
    {
        try
        {
            if (File.Exists(ProfilePath))
            {
                var json = File.ReadAllText(ProfilePath);
                _profile = JsonSerializer.Deserialize<UserProfile>(json) ?? new UserProfile();
            }
        }
        catch
        {
            _profile = new UserProfile();
        }
    }
    
    public void SaveProfile()
    {
        try
        {
            var directory = Path.GetDirectoryName(ProfilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);
            
            var json = JsonSerializer.Serialize(_profile, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ProfilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PROFILE] Erreur sauvegarde: {ex.Message}");
        }
    }
    
    public void AddExperience(int amount)
    {
        _profile.Experience += amount;
        
        while (_profile.Experience >= _profile.ExperienceToNextLevel)
        {
            _profile.Experience -= _profile.ExperienceToNextLevel;
            _profile.Level++;
            ToastService.Instance.Success("🎉 Niveau supérieur !", $"Vous êtes maintenant niveau {_profile.Level} - {_profile.RankTitle}");
        }
        
        SaveProfile();
    }
    
    public void UpdatePlayTime(int minutes)
    {
        _profile.TotalPlayTimeMinutes += minutes;
        _profile.LastActive = DateTime.Now;
        SaveProfile();
    }
    
    public void IncrementGamesPlayed()
    {
        _profile.GamesPlayed++;
        AddExperience(50); // +50 XP par jeu joué
    }
    
    public void IncrementAchievements()
    {
        _profile.AchievementsUnlocked++;
        AddExperience(25); // +25 XP par achievement
    }
    
    public void SetUsername(string username)
    {
        _profile.Username = username;
        SaveProfile();
    }
    
    public void SetAvatarColor(string color)
    {
        _profile.AvatarColor = color;
        SaveProfile();
    }
    
    public void SetAvatarGlyph(string glyph)
    {
        _profile.AvatarGlyph = glyph;
        SaveProfile();
    }
}
