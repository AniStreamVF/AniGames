using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public sealed partial class StorageViewModel : ObservableObject
{
    [ObservableProperty]
    private StorageInfo storageInfo = new();
    
    public StorageViewModel()
    {
        try
        {
            LoadStorageInfo();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[STORAGE] Erreur chargement: {ex.Message}");
        }
    }
    
    private void LoadStorageInfo()
    {
        try
        {
            StorageInfo = AppServices.Storage.GetStorageInfo();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[STORAGE] Erreur LoadStorageInfo: {ex.Message}");
        }
    }
    
    [RelayCommand]
    private void Refresh()
    {
        LoadStorageInfo();
        ToastService.Instance.Info("Storage", "Information updated");
    }
    
    [RelayCommand]
    private void ClearCache()
    {
        AppServices.Storage.ClearCache();
        LoadStorageInfo();
    }
}
