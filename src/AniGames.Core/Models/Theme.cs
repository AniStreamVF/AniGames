namespace AniGames.Core.Models;

/// <summary>Thème de l'interface AniGames.</summary>
public sealed class Theme
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PrimaryColor { get; set; } = "#6C8CFF";
    public string SecondaryColor { get; set; } = "#4ECDC4";
    public string BackgroundColor { get; set; } = "#1E1E24";
    public string TextColor { get; set; } = "#FFFFFF";
    public string AccentColor { get; set; } = "#6C8CFF";
    public bool IsDark { get; set; } = true;
    public bool IsBuiltIn { get; set; } = true;
    
    public static Theme Default => new()
    {
        Id = "default",
        Name = "AniGames Blue",
        PrimaryColor = "#6C8CFF",
        SecondaryColor = "#4ECDC4",
        BackgroundColor = "#1E1E24",
        TextColor = "#FFFFFF",
        AccentColor = "#6C8CFF",
        IsDark = true,
        IsBuiltIn = true
    };
    
    public static Theme Nintendo => new()
    {
        Id = "nintendo",
        Name = "Nintendo Red",
        PrimaryColor = "#E60012",
        SecondaryColor = "#FFD93D",
        BackgroundColor = "#1A1A1A",
        TextColor = "#FFFFFF",
        AccentColor = "#E60012",
        IsDark = true,
        IsBuiltIn = true
    };
    
    public static Theme Ocean => new()
    {
        Id = "ocean",
        Name = "Ocean Blue",
        PrimaryColor = "#0077BE",
        SecondaryColor = "#00CED1",
        BackgroundColor = "#0A1628",
        TextColor = "#FFFFFF",
        AccentColor = "#0077BE",
        IsDark = true,
        IsBuiltIn = true
    };
    
    public static Theme Forest => new()
    {
        Id = "forest",
        Name = "Forest Green",
        PrimaryColor = "#228B22",
        SecondaryColor = "#32CD32",
        BackgroundColor = "#0F1F0F",
        TextColor = "#FFFFFF",
        AccentColor = "#228B22",
        IsDark = true,
        IsBuiltIn = true
    };
    
    public static Theme Sunset => new()
    {
        Id = "sunset",
        Name = "Sunset Orange",
        PrimaryColor = "#FF6B35",
        SecondaryColor = "#FFD93D",
        BackgroundColor = "#1F1510",
        TextColor = "#FFFFFF",
        AccentColor = "#FF6B35",
        IsDark = true,
        IsBuiltIn = true
    };
    
    public static Theme Light => new()
    {
        Id = "light",
        Name = "Light Mode",
        PrimaryColor = "#2C3E50",
        SecondaryColor = "#3498DB",
        BackgroundColor = "#ECF0F1",
        TextColor = "#2C3E50",
        AccentColor = "#3498DB",
        IsDark = false,
        IsBuiltIn = true
    };
}
