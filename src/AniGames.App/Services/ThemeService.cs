using AniGames.Core.Models;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace AniGames.App.Services;

/// <summary>Service de gestion des thèmes.</summary>
public sealed class ThemeService
{
    private static readonly string ThemePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AniGames", "theme.json");
    
    private Theme _currentTheme = Theme.Default;
    
    public Theme CurrentTheme => _currentTheme;
    
    public event Action? ThemeChanged;
    
    public ThemeService()
    {
        LoadTheme();
    }
    
    public void LoadTheme()
    {
        try
        {
            if (File.Exists(ThemePath))
            {
                var json = File.ReadAllText(ThemePath);
                var themeId = JsonSerializer.Deserialize<string>(json);
                if (!string.IsNullOrEmpty(themeId))
                {
                    _currentTheme = GetThemeById(themeId) ?? Theme.Default;
                }
            }
        }
        catch
        {
            _currentTheme = Theme.Default;
        }
    }
    
    public void SaveTheme()
    {
        try
        {
            var directory = Path.GetDirectoryName(ThemePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);
            
            var json = JsonSerializer.Serialize(_currentTheme.Id, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ThemePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[THEME] Erreur sauvegarde: {ex.Message}");
        }
    }
    
    public void SetTheme(Theme theme)
    {
        _currentTheme = theme;
        SaveTheme();
        ThemeChanged?.Invoke();
        ToastService.Instance.Success("Thème appliqué", $"{theme.Name} est maintenant votre thème.");
    }
    
    public Theme GetThemeById(string id)
    {
        return id switch
        {
            "nintendo" => Theme.Nintendo,
            "ocean" => Theme.Ocean,
            "forest" => Theme.Forest,
            "sunset" => Theme.Sunset,
            "light" => Theme.Light,
            _ => Theme.Default
        };
    }
    
    public List<Theme> GetAllThemes()
    {
        return new List<Theme>
        {
            Theme.Default,
            Theme.Nintendo,
            Theme.Ocean,
            Theme.Forest,
            Theme.Sunset,
            Theme.Light
        };
    }
}
