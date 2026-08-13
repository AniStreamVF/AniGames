using CommunityToolkit.Mvvm.ComponentModel;

namespace AniGames.Downloader;

public enum DownloadStatus
{
    Queued,
    Downloading,
    Paused,
    Completed,
    Canceled,
    Error
}

public sealed partial class DownloadItem : ObservableObject
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Title { get; }
    public string Platform { get; }
    public long TotalSize { get; set; }
    public string FileName { get; }
    public string DownloadUrl { get; }
    public string DestinationPath { get; }

    [ObservableProperty] private long _bytesDownloaded;
    [ObservableProperty] private double _progressPercentage;
    [ObservableProperty] private double _downloadSpeed;
    [ObservableProperty] private TimeSpan _estimatedTimeRemaining;
    [ObservableProperty] private DownloadStatus _status;

    public string FormattedTotalSize => FormatSize(TotalSize);
    public string FormattedRemainingSize => FormatSize(TotalSize - BytesDownloaded);
    public string FormattedCurrentSpeed => $"{DownloadSpeed:F1} Mo/s";
    public string FormattedETA => $"{EstimatedTimeRemaining.Minutes:D2} min {EstimatedTimeRemaining.Seconds:D2}s";

    public DownloadItem(string title, string platform, long totalSize, string downloadUrl, string destinationPath, string fileName)
    {
        Title = title;
        Platform = platform;
        TotalSize = totalSize;
        DownloadUrl = downloadUrl;
        DestinationPath = destinationPath;
        FileName = fileName;
        Status = DownloadStatus.Queued;
    }

    private static string FormatSize(long bytes)
    {
        string[] sizes = ["o", "Ko", "Mo", "Go", "To"];
        int order = 0;
        double size = bytes;
        while (size >= 1024 && order < sizes.Length - 1)
        {
            order++;
            size /= 1024;
        }
        return $"{size:F1} {sizes[order]}";
    }
}