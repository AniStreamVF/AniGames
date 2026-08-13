namespace AniGames.Core.Models;

public enum GamePlatform
{
    Switch,
    WiiU,
    ThreeDS,
    N64,
    GameCube,
    Wii,
    PS2,
    PS3,
    PSP,
    PS1,
    Dreamcast,
    NES,
    SNES,
    GB,
    GBA,
    Genesis,
    Autre
}

public static class PlatformCatalog
{
    public static string GetDisplayName(GamePlatform platform) => platform switch
    {
        GamePlatform.Switch => "Nintendo Switch",
        GamePlatform.WiiU => "Wii U",
        GamePlatform.ThreeDS => "Nintendo 3DS",
        GamePlatform.N64 => "Nintendo 64",
        GamePlatform.GameCube => "GameCube",
        GamePlatform.Wii => "Nintendo Wii",
        GamePlatform.PS2 => "PlayStation 2",
        GamePlatform.PS3 => "PlayStation 3",
        GamePlatform.PSP => "PSP",
        GamePlatform.PS1 => "PlayStation",
        GamePlatform.Dreamcast => "Dreamcast",
        GamePlatform.NES => "NES",
        GamePlatform.SNES => "Super Nintendo",
        GamePlatform.GB => "Game Boy",
        GamePlatform.GBA => "Game Boy Advance",
        GamePlatform.Genesis => "Megadrive",
        _ => "PC"
    };

    public static string GetShortCode(GamePlatform platform) => platform switch
    {
        GamePlatform.Switch => "Switch",
        GamePlatform.WiiU => "Wii U",
        GamePlatform.ThreeDS => "3DS",
        GamePlatform.N64 => "N64",
        GamePlatform.GameCube => "GC",
        GamePlatform.Wii => "Wii",
        GamePlatform.PS2 => "PS2",
        GamePlatform.PS3 => "PS3",
        GamePlatform.PSP => "PSP",
        GamePlatform.PS1 => "PS1",
        GamePlatform.Dreamcast => "DC",
        GamePlatform.NES => "NES",
        GamePlatform.SNES => "SNES",
        GamePlatform.GB => "GB",
        GamePlatform.GBA => "GBA",
        GamePlatform.Genesis => "MD",
        _ => "PC"
    };

    public static string GetBadgeColor(GamePlatform platform) => platform switch
    {
        GamePlatform.Switch => "#E60012",     // Rouge Nintendo Switch
        GamePlatform.WiiU => "#0068B7",       // Bleu Wii U
        GamePlatform.ThreeDS => "#D1222A",    // Rouge 3DS
        GamePlatform.N64 => "#006633",        // Vert N64
        GamePlatform.GameCube => "#6C2D82",   // Violet GameCube
        GamePlatform.Wii => "#00A1E0",        // Bleu clair Wii
        GamePlatform.PS2 => "#003087",        // Bleu PlayStation
        GamePlatform.PS3 => "#00439C",        // Bleu PS3
        GamePlatform.PSP => "#000000",        // Noir PSP
        GamePlatform.PS1 => "#003791",        // Bleu PS1
        GamePlatform.Dreamcast => "#FF6600",  // Orange Dreamcast
        GamePlatform.NES => "#B52B20",        // Rouge NES
        GamePlatform.SNES => "#7B68AE",       // Violet SNES
        GamePlatform.GB => "#8BAC0F",         // Vert Game Boy
        GamePlatform.GBA => "#4A5DBE",        // Bleu GBA
        GamePlatform.Genesis => "#1C3FA4",    // Bleu Megadrive
        _ => "#333333"
    };
}