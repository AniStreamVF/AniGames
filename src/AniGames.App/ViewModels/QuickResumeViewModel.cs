using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace AniGames.App.ViewModels;

public sealed partial class QuickResumeViewModel : ObservableObject
{
    [ObservableProperty]
    private ObservableCollection<QuickResumeSlot> slots = new();
    
    public QuickResumeViewModel()
    {
        try
        {
            LoadSlots();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[QUICKRESUME] Erreur chargement: {ex.Message}");
        }
    }
    
    private void LoadSlots()
    {
        try
        {
            Slots.Clear();
            foreach (var slot in AppServices.QuickResume.Slots)
                Slots.Add(slot);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[QUICKRESUME] Erreur LoadSlots: {ex.Message}");
        }
    }
    
    [RelayCommand]
    private void Resume(int slotId)
    {
        var game = AppServices.QuickResume.ResumeFromSlot(slotId);
        if (game != null)
        {
            AppServices.Navigation.LaunchGame(game);
        }
    }
    
    [RelayCommand]
    private void Clear(int slotId)
    {
        AppServices.QuickResume.ClearSlot(slotId);
        LoadSlots();
    }
}
