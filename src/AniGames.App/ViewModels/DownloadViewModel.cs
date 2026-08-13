using System.Collections.ObjectModel;
using AniGames.App.Services;
using AniGames.Downloader;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public sealed partial class DownloadViewModel : ObservableObject
{
    private readonly DownloadManager _downloadManager;

    public ObservableCollection<DownloadItem> ActiveDownloads => _downloadManager.Downloads;

    [ObservableProperty] private int _activeDownloadsCount;

    public DownloadViewModel(DownloadManager downloadManager)
    {
        _downloadManager = downloadManager;
        // S'abonner aux changements de la collection pour mettre à jour le compteur
        ActiveDownloads.CollectionChanged += (s, e) => UpdateActiveDownloadsCount();
        // Initialiser la valeur
        UpdateActiveDownloadsCount();
    }

    private void UpdateActiveDownloadsCount()
    {
        ActiveDownloadsCount = ActiveDownloads.Count(d => d.Status == DownloadStatus.Downloading);
    }

    [RelayCommand]
    public void Pause(DownloadItem item)
    {
        _downloadManager.PauseDownload(item);
    }

    [RelayCommand]
    public void Resume(DownloadItem item)
    {
        _downloadManager.ResumeDownload(item);
    }

    [RelayCommand]
    public void Cancel(DownloadItem item)
    {
        _downloadManager.CancelDownload(item);
    }

    [RelayCommand]
    public void Prioritize(DownloadItem item)
    {
        _downloadManager.PrioritizeDownload(item);
    }

    [RelayCommand]
    private void Back() => AppServices.Navigation.Back();
}