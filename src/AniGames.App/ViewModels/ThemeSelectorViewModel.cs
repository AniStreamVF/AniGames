using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace AniGames.App.ViewModels;

public sealed partial class ThemeSelectorViewModel : ObservableObject
{
    [ObservableProperty]
    private ObservableCollection<Theme> themes = new();
    
    [ObservableProperty]
    private Theme currentTheme;
    
    public ThemeSelectorViewModel()
    {
        try
        {
            LoadThemes();
            CurrentTheme = AppServices.Theme.CurrentTheme;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[THEME] Erreur chargement: {ex.Message}");
            CurrentTheme = AniGames.Core.Models.Theme.Default;
        }
    }
    
    private void LoadThemes()
    {
        try
        {
            Themes.Clear();
            foreach (var theme in AppServices.Theme.GetAllThemes())
                Themes.Add(theme);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[THEME] Erreur LoadThemes: {ex.Message}");
        }
    }
    
    [RelayCommand]
    private void SelectTheme(Theme theme)
    {
        AppServices.Theme.SetTheme(theme);
        CurrentTheme = theme;
    }
}
