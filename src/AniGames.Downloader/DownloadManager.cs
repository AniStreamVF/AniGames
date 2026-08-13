using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using Microsoft.Extensions.Logging;

namespace AniGames.Downloader;

public sealed class DownloadManager : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<DownloadManager> _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _semaphore = new(2); // Limite de 2 téléchargements simultanés
    private readonly object _sync = new();
    private bool _disposed;

    public ObservableCollection<DownloadItem> Downloads { get; } = new();

    public DownloadManager(HttpClient httpClient, ILogger<DownloadManager> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        Task.Run(() => ProcessDownloadQueueAsync(_cts.Token));
    }

    public void AddDownload(DownloadItem item)
    {
        lock (_sync) Downloads.Add(item);
        _logger.LogInformation("Téléchargement ajouté : {Title}", item.Title);
    }

    public void PauseDownload(DownloadItem item)
    {
        if (item.Status == DownloadStatus.Downloading)
        {
            item.Status = DownloadStatus.Paused;
            _logger.LogInformation("Téléchargement mis en pause : {Title}", item.Title);
        }
    }

    public void ResumeDownload(DownloadItem item)
    {
        if (item.Status == DownloadStatus.Paused)
        {
            item.Status = DownloadStatus.Queued;
            _logger.LogInformation("Téléchargement repris : {Title}", item.Title);
        }
    }

    public void CancelDownload(DownloadItem item)
    {
        if (item.Status is DownloadStatus.Downloading or DownloadStatus.Queued or DownloadStatus.Paused)
        {
            item.Status = DownloadStatus.Canceled;
            // Le fichier partiel est supprimé par la tâche de téléchargement elle-même après fermeture du flux.
            _logger.LogInformation("Téléchargement annulé : {Title}", item.Title);
        }
    }

    public void PrioritizeDownload(DownloadItem item)
    {
        lock (_sync)
        {
            var currentIndex = Downloads.IndexOf(item);
            if (currentIndex > 0)
            {
                Downloads.Move(currentIndex, 0);
                _logger.LogInformation("Téléchargement priorisé : {Title}", item.Title);
            }
        }
    }

    private async Task ProcessDownloadQueueAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                DownloadItem? nextDownload;
                lock (_sync)
                {
                    nextDownload = Downloads.FirstOrDefault(d => d.Status == DownloadStatus.Queued);
                }
                if (nextDownload != null)
                {
                    await _semaphore.WaitAsync(cancellationToken);
                    // Le sémaphore est libéré dans le finally de DownloadFileAsync (pas via ContinueWith, qui fuit sur annulation).
                    _ = DownloadFileAsync(nextDownload, cancellationToken);
                }
                await Task.Delay(500, cancellationToken);
            }
        }
        catch (OperationCanceledException) { /* Arrêt propre */ }
        catch (Exception ex) { _logger.LogError(ex, "Boucle de téléchargement terminée par erreur"); }
    }

    private async Task DownloadFileAsync(DownloadItem item, CancellationToken cancellationToken)
    {
        var filePath = Path.Combine(item.DestinationPath, item.FileName);
        try
        {
            item.Status = DownloadStatus.Downloading;
            if (!Directory.Exists(item.DestinationPath))
                Directory.CreateDirectory(item.DestinationPath);

            long startPos = 0;
            
            if (File.Exists(filePath))
            {
                startPos = new FileInfo(filePath).Length;
            }

            var request = new HttpRequestMessage(HttpMethod.Get, item.DownloadUrl);
            if (startPos > 0)
            {
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(startPos, null);
            }

            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            // Si le serveur ne supporte pas le resume (200 au lieu de 206), recommencer depuis le début
            if (startPos > 0 && response.StatusCode != System.Net.HttpStatusCode.PartialContent)
            {
                startPos = 0;
                if (File.Exists(filePath)) File.Delete(filePath);
            }
            
            var contentLength = response.Content.Headers.ContentLength ?? 0;
            var totalLength = startPos + contentLength;
            item.TotalSize = totalLength;
            
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var fileStream = new FileStream(filePath, startPos > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);
            
            var buffer = new byte[81920];
            int bytesRead;
            long totalBytesRead = startPos;
            var speedStopwatch = System.Diagnostics.Stopwatch.StartNew();
            long lastBytesRead = startPos;

            while ((bytesRead = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                while (item.Status == DownloadStatus.Paused)
                {
                    await Task.Delay(1000, cancellationToken);
                    if (item.Status != DownloadStatus.Downloading)
                        speedStopwatch.Restart();
                }
                
                if (item.Status == DownloadStatus.Canceled)
                    break;

                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                totalBytesRead += bytesRead;
                
                item.BytesDownloaded = totalBytesRead;
                // Protection contre NaN si TotalSize == 0
                if (item.TotalSize > 0)
                    item.ProgressPercentage = (double)totalBytesRead / item.TotalSize * 100;

                if (speedStopwatch.ElapsedMilliseconds >= 1000)
                {
                    var bytesInInterval = totalBytesRead - lastBytesRead;
                    item.DownloadSpeed = bytesInInterval / 1024.0 / 1024.0;
                    var remainingBytes = item.TotalSize - totalBytesRead;
                    if (item.DownloadSpeed > 0 && remainingBytes > 0)
                    {
                        item.EstimatedTimeRemaining = TimeSpan.FromSeconds(remainingBytes / (item.DownloadSpeed * 1024 * 1024));
                    }
                    lastBytesRead = totalBytesRead;
                    speedStopwatch.Restart();
                }
            }

            if (item.Status == DownloadStatus.Canceled)
            {
                // Le fichier partiel est supprimé dans le finally
            }
            else
            {
                item.Status = DownloadStatus.Completed;
                item.ProgressPercentage = 100;
                item.DownloadSpeed = 0;
                _logger.LogInformation("Téléchargement terminé : {Title}", item.Title);
            }
        }
        catch (OperationCanceledException)
        {
            item.Status = DownloadStatus.Canceled;
        }
        catch (Exception ex)
        {
            item.Status = DownloadStatus.Error;
            _logger.LogError(ex, "Erreur lors du téléchargement de {Title}", item.Title);
        }
        finally
        {
            _semaphore.Release();
            // Supprimer le fichier partiel si annulé
            if (item.Status == DownloadStatus.Canceled)
            {
                try { if (File.Exists(filePath)) File.Delete(filePath); } catch { }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _cts.Cancel();
        _cts.Dispose();
        _semaphore.Dispose();
        _disposed = true;
    }
}