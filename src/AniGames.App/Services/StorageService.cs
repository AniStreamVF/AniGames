using AniGames.Core.Models;
using System.IO;

namespace AniGames.App.Services;

/// <summary>Service de gestion du stockage de la console.</summary>
public sealed class StorageService
{
    private readonly string _storageRoot;
    
    public StorageService()
    {
        _storageRoot = AppServices.Ui.StorageRoot;
    }
    
    public StorageInfo GetStorageInfo()
    {
        var info = new StorageInfo();
        
        try
        {
            var driveInfo = new DriveInfo(Path.GetPathRoot(_storageRoot) ?? _storageRoot);
            info.TotalSpaceBytes = driveInfo.TotalSize;
            info.UsedSpaceBytes = driveInfo.TotalSize - driveInfo.AvailableFreeSpace;
            info.FreeSpaceBytes = driveInfo.AvailableFreeSpace;
        }
        catch
        {
            // Lecteur illisible : on laisse les valeurs à 0 plutôt que d'inventer des chiffres.
        }
        
        // Calculate sizes of different folders
        var romsDir = Path.Combine(_storageRoot, "ROMs");
        var savesDir = Path.Combine(_storageRoot, "Saves");
        var screenshotsDir = Path.Combine(_storageRoot, "Screenshots");
        var downloadsDir = Path.Combine(_storageRoot, "Downloads");
        
        info.GamesSizeBytes = CalculateDirectorySize(romsDir);
        info.SavesSizeBytes = CalculateDirectorySize(savesDir);
        info.ScreenshotsSizeBytes = CalculateDirectorySize(screenshotsDir);
        info.DownloadsSizeBytes = CalculateDirectorySize(downloadsDir);
        
        // Count files
        info.GamesCount = CountFiles(romsDir, new[] { ".iso", ".wad", ".xci", ".nsp", ".zip", ".rar", ".7z" });
        info.SaveFilesCount = CountFiles(savesDir, new[] { ".sav", ".srm", ".state" });
        info.ScreenshotCount = CountFiles(screenshotsDir, new[] { ".png", ".jpg", ".jpeg" });
        info.DownloadCount = CountFiles(downloadsDir, new[] { "*.*" });
        
        return info;
    }
    
    private long CalculateDirectorySize(string path)
    {
        if (!Directory.Exists(path))
            return 0;
        
        long size = 0;
        try
        {
            var files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);
            foreach (var file in files)
            {
                try
                {
                    size += new FileInfo(file).Length;
                }
                catch { }
            }
        }
        catch { }
        
        return size;
    }
    
    private int CountFiles(string path, string[] extensions)
    {
        if (!Directory.Exists(path))
            return 0;
        
        int count = 0;
        try
        {
            foreach (var ext in extensions)
            {
                // Les extensions doivent devenir un motif (*.iso) pour correspondre aux fichiers.
                var pattern = ext.StartsWith('*') ? ext : "*" + ext;
                count += Directory.GetFiles(path, pattern, SearchOption.AllDirectories).Length;
            }
        }
        catch { }
        
        return count;
    }
    
    public void ClearCache()
    {
        try
        {
            var cacheDir = Path.Combine(_storageRoot, "Cache");
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
                Directory.CreateDirectory(cacheDir);
            }
            
            var tempDir = Path.Combine(_storageRoot, "Temp");
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
                Directory.CreateDirectory(tempDir);
            }
            
            ToastService.Instance.Success("Cache vidé", "Le cache et les fichiers temporaires ont été supprimés.");
        }
        catch (Exception ex)
        {
            ToastService.Instance.Error("Erreur", $"Impossible de vider le cache: {ex.Message}");
        }
    }
}
