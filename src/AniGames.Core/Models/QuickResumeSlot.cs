namespace AniGames.Core.Models;

/// <summary>Slot de Quick Resume pour reprise rapide des jeux.</summary>
public sealed class QuickResumeSlot
{
    public int Id { get; set; }
    public Game? Game { get; set; }
    public DateTime LastResume { get; set; }
    public string? ScreenshotPath { get; set; }
    public int ResumeCount { get; set; }
    public bool IsActive => Game != null;
    public TimeSpan TimeSinceResume => DateTime.Now - LastResume;
    
    public string TimeSinceLabel
    {
        get
        {
            var diff = TimeSinceResume;
            if (diff.TotalMinutes < 1) return "À l'instant";
            if (diff.TotalMinutes < 60) return $"Il y a {(int)diff.TotalMinutes} min";
            if (diff.TotalHours < 24) return $"Il y a {(int)diff.TotalHours} h";
            if (diff.TotalDays < 7) return $"Il y a {(int)diff.TotalDays} j";
            return LastResume.ToString("dd MMM");
        }
    }
}
