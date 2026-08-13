namespace AniGames.Core.Models;

public sealed class Achievement
{
    public int Id { get; set; }
    public int GameId { get; set; }
    public string GameTitle { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public TrophyRarity Rarity { get; set; }
    public int Points { get; set; }
    public bool IsUnlocked { get; set; }
    public DateTime? UnlockedAt { get; set; }
    public string Glyph { get; set; } = "\uE6AF";
}