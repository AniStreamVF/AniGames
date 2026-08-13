namespace AniGames.Core.Models;

/// <summary>Profil utilisateur de la console AniGames.</summary>
public sealed class UserProfile
{
    public int Id { get; set; }
    public string Username { get; set; } = "Joueur";
    public string AvatarColor { get; set; } = "#6C8CFF";
    public string AvatarGlyph { get; set; } = "\uE77B"; // Mii par défaut
    public int Level { get; set; } = 1;
    public int Experience { get; set; }
    public int ExperienceToNextLevel => Level * 100;
    public double LevelProgress => (double)Experience / ExperienceToNextLevel;
    public int TotalPlayTimeMinutes { get; set; }
    public int GamesPlayed { get; set; }
    public int AchievementsUnlocked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime LastActive { get; set; } = DateTime.Now;
    public bool IsOnline { get; set; } = true;
    public string Status { get; set; } = "En ligne";
    public string Region { get; set; } = "EUR";
    public string PreferredLanguage { get; set; } = "fr";
    public bool DarkMode { get; set; } = true;
    public bool NotificationsEnabled { get; set; } = true;
    public bool AutoUpdates { get; set; } = true;
    
    // Statistiques supplémentaires
    public int FavoriteGenre { get; set; } // ID du genre favori
    public string MostPlayedPlatform { get; set; } = "Wii U";
    public int OnlineMatches { get; set; }
    public int CoopSessions { get; set; }
    
    public string RankTitle => Level switch
    {
        >= 50 => "🏆 Légende AniGames",
        >= 40 => "🥇 Maître",
        >= 30 => "🥈 Expert",
        >= 20 => "🥉 Vétéran",
        >= 10 => "⭐ Avancé",
        >= 5 => "🎮 Habitué",
        _ => "🌱 Débutant"
    };
    
    public string PlayTimeLabel
    {
        get
        {
            var hours = TotalPlayTimeMinutes / 60;
            var days = hours / 24;
            return days > 0 ? $"{days}j {hours % 24}h" : $"{hours}h";
        }
    }
}
