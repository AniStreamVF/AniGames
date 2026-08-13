namespace AniGames.Core.Models;

public sealed class PlayerProfile
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = "Mouns";
    public string AvatarGlyph { get; set; } = "\uE77B";
    public string AvatarColor { get; set; } = "#6C8CFF";
    public string Tagline { get; set; } = "Explorateur de mondes";
    public int Level { get; set; } = 12;
    public int Xp { get; set; } = 3840;
    public int XpTarget { get; set; } = 5000;

    public int HoursPlayed { get; set; } = 142;
    public int GamesLaunched { get; set; } = 87;
    public int GamesCompleted { get; set; } = 23;

    public double LevelProgress => XpTarget <= 0 ? 0 : (double)Xp / XpTarget;
}