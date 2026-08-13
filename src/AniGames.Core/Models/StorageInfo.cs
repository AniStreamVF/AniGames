namespace AniGames.Core.Models;

/// <summary>Informations sur le stockage de la console.</summary>
public sealed class StorageInfo
{
    public long TotalSpaceBytes { get; set; }
    public long UsedSpaceBytes { get; set; }
    public long FreeSpaceBytes { get; set; }
    
    public long GamesSizeBytes { get; set; }
    public long SavesSizeBytes { get; set; }
    public long ScreenshotsSizeBytes { get; set; }
    public long DownloadsSizeBytes { get; set; }
    
    public double UsedPercentage => TotalSpaceBytes > 0 ? (double)UsedSpaceBytes / TotalSpaceBytes * 100 : 0;
    public double FreePercentage => TotalSpaceBytes > 0 ? (double)FreeSpaceBytes / TotalSpaceBytes * 100 : 0;
    
    public string TotalSpaceGB => FormatBytes(TotalSpaceBytes);
    public string UsedSpaceGB => FormatBytes(UsedSpaceBytes);
    public string FreeSpaceGB => FormatBytes(FreeSpaceBytes);
    public string GamesSizeGB => FormatBytes(GamesSizeBytes);
    public string SavesSizeGB => FormatBytes(SavesSizeBytes);
    public string ScreenshotsSizeGB => FormatBytes(ScreenshotsSizeBytes);
    public string DownloadsSizeGB => FormatBytes(DownloadsSizeBytes);
    
    private string FormatBytes(long bytes)
    {
        double gb = bytes / (1024.0 * 1024.0 * 1024.0);
        return gb >= 1024 ? $"{gb / 1024:F1} TB" : $"{gb:F1} GB";
    }
    
    public int GamesCount { get; set; }
    public int SaveFilesCount { get; set; }
    public int ScreenshotCount { get; set; }
    public int DownloadCount { get; set; }
}
