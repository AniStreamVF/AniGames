using AniGames.Core.Models;

namespace AniGames.Emulators;

/// <summary>Configuration d'un émulateur (où le télécharger, comment le lancer, quelles extensions il supporte).</summary>
public sealed class EmulatorConfig
{
    public required string Name { get; init; }
    public required GamePlatform Platform { get; init; }
    public required string DownloadUrl { get; init; }
    public required string[] RomExtensions { get; init; }
    public required string ExecutablePath { get; init; }
    public required string CommandLineArgs { get; init; }
    public bool IsPortable { get; init; } = true;
    public string? ExtractionFolder { get; init; }
}

/// <summary>Catalogue des émulateurs supportés avec leurs URLs de téléchargement.</summary>
public static class EmulatorCatalog
{
    public static readonly EmulatorConfig[] All = new[]
    {
        // Cemu (Wii U) - Portable
        new EmulatorConfig
        {
            Name = "Cemu",
            Platform = GamePlatform.WiiU,
            DownloadUrl = "https://github.com/cemu-project/Cemu/releases/download/v2.0-88/cemu_2.0-88.zip",
            RomExtensions = new[] { ".wud", ".wux", ".iso", ".wad", ".rpx", ".app" },
            ExecutablePath = "Cemu.exe",
            CommandLineArgs = "-f -g \"{0}\"", // -f = fullscreen, -g = game path
            IsPortable = true,
            ExtractionFolder = "cemu_2.0-88"
        },
        
        // Dolphin (GameCube + Wii)
        new EmulatorConfig
        {
            Name = "Dolphin",
            Platform = GamePlatform.GameCube,
            DownloadUrl = "https://github.com/dolphin-emu/dolphin/releases/download/2407/dolphin-2407-x64.zip",
            RomExtensions = new[] { ".iso", ".gcm", ".gcz", ".ciso", ".wbfs", ".wad", ".dol", ".elf" },
            ExecutablePath = "Dolphin.exe",
            CommandLineArgs = "-e \"{0}\"",
            IsPortable = true,
        },

        // PPSSPP (PSP)
        new EmulatorConfig
        {
            Name = "PPSSPP",
            Platform = GamePlatform.PSP,
            DownloadUrl = "https://github.com/hrydgard/ppsspp/releases/download/v1.17.1/ppsspp_win.zip",
            RomExtensions = new[] { ".iso", ".cso", ".pbp", ".elf", ".prx" },
            ExecutablePath = "PPSSPPWindows64.exe",
            CommandLineArgs = "\"{0}\"",
            IsPortable = true
        },

        // PCSX2 (PS2)
        new EmulatorConfig
        {
            Name = "PCSX2",
            Platform = GamePlatform.PS2,
            DownloadUrl = "https://github.com/PCSX2/pcsx2/releases/download/v2.6.3/pcsx2-v2.6.3-windows-x64-Qt.7z",
            RomExtensions = new[] { ".iso", ".bin", ".cue", ".img", ".mdf", ".nrg", ".gz" },
            ExecutablePath = "pcsx2-qt.exe",
            CommandLineArgs = "\"{0}\"",
            IsPortable = true
        },

        // Project64 (N64)
        new EmulatorConfig
        {
            Name = "Project64",
            Platform = GamePlatform.N64,
            DownloadUrl = "https://github.com/project64/project64/releases/download/v3.0.1/Project64-Dev-3.0.1-5664-922c222.zip",
            RomExtensions = new[] { ".z64", ".n64", ".v64", ".rom" },
            ExecutablePath = "Project64.exe",
            CommandLineArgs = "\"{0}\"",
            IsPortable = true
        },

        // Ryujinx (Switch)
        new EmulatorConfig
        {
            Name = "Ryujinx",
            Platform = GamePlatform.Switch,
            DownloadUrl = "https://github.com/Ryujinx/release-channel-master/releases/download/1.1.1220/ryujinx-1.1.1220-win_x64.zip",
            RomExtensions = new[] { ".nsp", ".xci", ".nca", ".nro", ".nso" },
            ExecutablePath = "Ryujinx.exe",
            CommandLineArgs = "\"{0}\"",
            IsPortable = true
        },

        // Redream (Dreamcast)
        new EmulatorConfig
        {
            Name = "Redream",
            Platform = GamePlatform.Dreamcast,
            DownloadUrl = "https://redream.io/download/redream.x86_64-windows-v1.5.0.zip",
            RomExtensions = new[] { ".gdi", ".cdi", ".chd" },
            ExecutablePath = "redream.exe",
            CommandLineArgs = "\"{0}\"",
            IsPortable = true
        },

        // Lime3DS (3DS) - Fork actif de Citra
        new EmulatorConfig
        {
            Name = "Lime3DS",
            Platform = GamePlatform.ThreeDS,
            DownloadUrl = "https://github.com/Lime3DS/Lime3DS/releases/download/2119/lime3ds-msvc-windows-2119.zip",
            RomExtensions = new[] { ".3ds", ".cia", ".cci", ".cxi", ".app", ".ncch" },
            ExecutablePath = "lime.exe",
            CommandLineArgs = "\"{0}\"",
            IsPortable = true
        }
    };

    public static EmulatorConfig? GetForPlatform(GamePlatform platform)
    {
        return All.FirstOrDefault(e => e.Platform == platform);
    }
}
