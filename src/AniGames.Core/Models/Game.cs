namespace AniGames.Core.Models;

/// <summary>Jeu de la bibliothèque / catalogue AniGames.</summary>
public sealed class Game
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public GamePlatform Platform { get; set; }
    public string Genre { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string CoverColor { get; set; } = "#6C8CFF";
    public string? CoverUrl { get; set; }
    public string? BackgroundUrl { get; set; }
    public int Metacritic { get; set; }
    public string? Developer { get; set; }
    public string? Publisher { get; set; }
    public int ReleaseYear { get; set; }

    public int TimePlayedMinutes { get; set; }
    public int Sessions { get; set; }
    public bool IsFavorite { get; set; }
    public bool IsInstalled { get; set; }
    public bool InLibrary { get; set; }
    public double Progress { get; set; }
    public double Rating { get; set; }
    public DateTime? LastPlayed { get; set; }

    /// <summary>1 = gratuit, sinon prix en unités AniCoins.</summary>
    public decimal Price { get; set; }

    /// <summary>Chemin vers le fichier ROM sur le disque (null si jeu du catalogue uniquement).</summary>
    public string? RomPath { get; set; }

    public List<Achievement> Achievements { get; set; } = new();

    public string TimePlayedLabel
    {
        get
        {
            var h = TimePlayedMinutes / 60;
            var m = TimePlayedMinutes % 60;
            return h > 0 ? $"{h} h {m:D2}" : $"{m} min";
        }
    }

    public string LastPlayedLabel
    {
        get
        {
            if (LastPlayed is null) return "Jamais joué";
            var diff = DateTime.Now - LastPlayed.Value;
            if (diff.TotalMinutes < 60) return "Aujourd'hui";
            if (diff.TotalHours < 24) return "Aujourd'hui";
            if (diff.TotalDays < 2) return "Hier";
            if (diff.TotalDays < 7) return $"Il y a {Math.Max(1, (int)diff.TotalDays)} j";
            return LastPlayed.Value.ToString("dd MMM", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
        }
    }
}