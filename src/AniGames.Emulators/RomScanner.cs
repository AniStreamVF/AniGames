using System.IO;
using System.Text.RegularExpressions;
using AniGames.Core.Models;

namespace AniGames.Emulators;

/// <summary>ROM détectée dans le système de fichiers.</summary>
public sealed class ScannedRom
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required GamePlatform Platform { get; init; }
    public required string GameTitle { get; init; }
    public required long FileSizeBytes { get; init; }
    public required DateTime LastModified { get; init; }
}

/// <summary>Scanner de ROMs - détecte automatiquement les jeux dans les dossiers ROMs.</summary>
public sealed class RomScanner
{
    private readonly List<string> _romRoots = new();

    public RomScanner(string defaultRomsPath)
    {
        AddSearchPath(defaultRomsPath);
        // Scanne également C:\AniGames\ROMs s'il existe
        AddSearchPath(@"C:\AniGames\ROMs");
    }

    public void AddSearchPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!_romRoots.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                Directory.CreateDirectory(path);
                _romRoots.Add(path);
            }
            catch { }
        }
    }

    /// <summary>Scanne tous les dossiers de ROMs et retourne les ROMs/jeux détectés.</summary>
    public List<ScannedRom> ScanAll()
    {
        var results = new List<ScannedRom>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in _romRoots)
        {
            if (!Directory.Exists(root)) continue;

            // 1. Parcours des sous-dossiers principaux du dossier ROMs (ex: Nintendo Wii U, WiiU, Switch, etc.)
            foreach (var subDir in Directory.GetDirectories(root))
            {
                var dirName = Path.GetFileName(subDir);
                var platform = ResolvePlatform(dirName);
                if (platform == null) continue;

                var config = EmulatorCatalog.GetForPlatform(platform.Value);
                var extensions = config?.RomExtensions ?? GetDefaultExtensions(platform.Value);

                var roms = ScanPlatformFolder(platform.Value, subDir, extensions);
                foreach (var rom in roms)
                {
                    if (seenPaths.Add(rom.FilePath))
                    {
                        results.Add(rom);
                    }
                }
            }
        }

        return results;
    }

    private static GamePlatform? ResolvePlatform(string name)
    {
        var clean = name.Trim().ToLowerInvariant();
        if (clean.Contains("wii u") || clean.Contains("wiiu")) return GamePlatform.WiiU;
        if (clean.Contains("wii")) return GamePlatform.Wii;
        if (clean.Contains("3ds") || clean.Contains("nintendo 3ds") || clean.Contains("three ds") || clean.Contains("threeds")) return GamePlatform.ThreeDS;
        if (clean.Contains("switch")) return GamePlatform.Switch;
        if (clean.Contains("ps3") || clean.Contains("playstation 3") || clean.Contains("playstation3")) return GamePlatform.PS3;
        if (clean.Contains("ps2") || clean.Contains("playstation 2") || clean.Contains("playstation2")) return GamePlatform.PS2;
        if (clean.Contains("psp") || clean.Contains("playstation portable")) return GamePlatform.PSP;
        if (clean.Contains("ps1") || clean.Contains("playstation 1") || clean.Contains("playstation1")) return GamePlatform.PS1;
        if (clean.Contains("gamecube") || clean.Contains("game cube") || clean.Equals("ngc")) return GamePlatform.GameCube;
        if (clean.Contains("n64") || clean.Contains("nintendo 64") || clean.Contains("nintendo64")) return GamePlatform.N64;
        if (clean.Contains("dreamcast")) return GamePlatform.Dreamcast;
        if (clean.Contains("nes") || clean.Contains("nintendo entertainment")) return GamePlatform.NES;
        if (clean.Contains("snes") || clean.Contains("super nintendo") || clean.Contains("super nes")) return GamePlatform.SNES;
        if (clean.Contains("gba") || clean.Contains("game boy advance")) return GamePlatform.GBA;
        if (clean.Contains("game boy") || clean.Contains("gameboy") || clean.Contains("gb")) return GamePlatform.GB;
        if (clean.Contains("genesis") || clean.Contains("megadrive") || clean.Contains("mega drive")) return GamePlatform.Genesis;
        return null;
    }

    private static string[] GetDefaultExtensions(GamePlatform platform) => platform switch
    {
        GamePlatform.WiiU => new[] { ".wud", ".wux", ".iso", ".wad", ".rpx", ".elf", ".app", ".tik", ".tmd" },
        GamePlatform.Wii => new[] { ".iso", ".wbfs", ".wad", ".dol", ".elf", ".gcm" },
        GamePlatform.ThreeDS => new[] { ".3ds", ".cia", ".cci", ".cxi", ".app", ".ncch" },
        GamePlatform.Switch => new[] { ".nsp", ".xci", ".nca", ".nro", ".nso" },
        GamePlatform.GameCube => new[] { ".iso", ".gcm", ".gcz", ".ciso", ".wbfs", ".wad", ".dol", ".elf" },
        GamePlatform.PS3 => new[] { ".pkg", ".self", ".sprx", ".prx" },
        GamePlatform.PS2 => new[] { ".iso", ".bin", ".cue", ".img", ".mdf", ".nrg", ".gz" },
        GamePlatform.PSP => new[] { ".iso", ".cso", ".pbp", ".elf", ".prx" },
        GamePlatform.PS1 => new[] { ".bin", ".cue", ".iso", ".pbp", ".img" },
        GamePlatform.N64 => new[] { ".z64", ".n64", ".v64", ".rom" },
        GamePlatform.Dreamcast => new[] { ".gdi", ".cdi", ".chd" },
        GamePlatform.NES => new[] { ".nes", ".unf", ".unif" },
        GamePlatform.SNES => new[] { ".smc", ".sfc", ".swc", ".fig" },
        GamePlatform.GB => new[] { ".gb", ".gbc", ".dmg" },
        GamePlatform.GBA => new[] { ".gba" },
        GamePlatform.Genesis => new[] { ".gen", ".md", ".bin", ".smd" },
        _ => Array.Empty<string>()
    };

    private List<ScannedRom> ScanPlatformFolder(GamePlatform platform, string folderPath, string[] extensions)
    {
        var results = new List<ScannedRom>();

        try
        {
            // Détection spécifique pour les structures de jeux Wii U (NUS / Loadiine / dossiers bruts)
            if (platform == GamePlatform.WiiU)
            {
                var gameDirs = Directory.GetDirectories(folderPath, "*", SearchOption.AllDirectories);
                var processedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var gDir in gameDirs)
                {
                    var files = Directory.GetFiles(gDir);
                    if (files.Length == 0) continue;

                    // Pour Cemu, on cherche le fichier .rpx dans le dossier code/ (format loadiine/extrait)
                    // Structure typique: GameFolder/code/game.rpx
                    string? targetFile = null;
                    string trackingDir = gDir; // Utilisé pour éviter les doublons
                    
                    // Cas 1: Si c'est un dossier "code", chercher le .rpx directement
                    if (gDir.EndsWith("code", StringComparison.OrdinalIgnoreCase))
                    {
                        targetFile = files.FirstOrDefault(f => f.EndsWith(".rpx", StringComparison.OrdinalIgnoreCase));
                    }
                    
                    // Cas 2: Si le dossier contient un sous-dossier "code", chercher le .rpx dedans
                    if (targetFile == null && Directory.Exists(Path.Combine(gDir, "code")))
                    {
                        var codeFiles = Directory.GetFiles(Path.Combine(gDir, "code"));
                        targetFile = codeFiles.FirstOrDefault(f => f.EndsWith(".rpx", StringComparison.OrdinalIgnoreCase));
                    }
                    
                    // Cas 3: Fallback - fichiers .rpx, .wud, .wux à la racine, ou title.tik pour détecter le jeu
                    if (targetFile == null)
                    {
                        targetFile = files.FirstOrDefault(f => f.EndsWith(".rpx", StringComparison.OrdinalIgnoreCase))
                            ?? files.FirstOrDefault(f => f.EndsWith(".wud", StringComparison.OrdinalIgnoreCase))
                            ?? files.FirstOrDefault(f => f.EndsWith(".wux", StringComparison.OrdinalIgnoreCase));
                    }

                    if (targetFile != null)
                    {
                        // Détermine le nom du jeu depuis la structure du dossier
                        var dirInfo = new DirectoryInfo(gDir);
                        var folderName = dirInfo.Name;
                        
                        // Si on est dans "code", remonte au parent pour avoir le nom du jeu
                        if (folderName.Equals("code", StringComparison.OrdinalIgnoreCase))
                        {
                            folderName = dirInfo.Parent?.Name ?? folderName;
                            // Utilise le dossier parent comme référence pour éviter les doublons
                            trackingDir = dirInfo.Parent?.FullName ?? trackingDir;
                        }
                        
                        // Ignore les noms de dossiers génériques
                        if (folderName.Equals("DATA", StringComparison.OrdinalIgnoreCase) ||
                            folderName.Equals("EUR", StringComparison.OrdinalIgnoreCase) ||
                            folderName.Equals("GAMES", StringComparison.OrdinalIgnoreCase) ||
                            folderName.Equals("USA", StringComparison.OrdinalIgnoreCase) ||
                            folderName.Equals("JAP", StringComparison.OrdinalIgnoreCase))
                        {
                            folderName = dirInfo.Parent?.Name ?? folderName;
                        }

                        var title = CleanRomTitle(folderName);
                        
                        // Évite les doublons (même dossier de jeu scanné plusieurs fois)
                        if (!processedDirs.Contains(trackingDir))
                        {
                            processedDirs.Add(trackingDir);
                            var fInfo = new FileInfo(targetFile);
                            results.Add(new ScannedRom
                            {
                                FilePath = targetFile,
                                FileName = fInfo.Name,
                                Platform = platform,
                                GameTitle = title,
                                FileSizeBytes = fInfo.Length,
                                LastModified = fInfo.LastWriteTime
                            });
                        }
                    }
                }
            }

            // Scanner standard pour les fichiers isolés avec extensions valides (.iso, .nsp, .z64, etc.)
            var allFiles = Directory.GetFiles(folderPath, "*.*", SearchOption.AllDirectories)
                .Where(f => extensions.Any(ext => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            foreach (var filePath in allFiles)
            {
                try
                {
                    var fileInfo = new FileInfo(filePath);
                    var fileName = Path.GetFileNameWithoutExtension(filePath);

                    // Évite de doubler les fichiers internes .app/.h3 s'ils appartiennent à un jeu Wii U déjà scanné
                    if (platform == GamePlatform.WiiU && (filePath.EndsWith(".app", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".h3", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    var gameTitle = CleanRomTitle(fileName);

                    results.Add(new ScannedRom
                    {
                        FilePath = filePath,
                        FileName = fileInfo.Name,
                        Platform = platform,
                        GameTitle = gameTitle,
                        FileSizeBytes = fileInfo.Length,
                        LastModified = fileInfo.LastWriteTime
                    });
                }
                catch { }
            }
        }
        catch { }

        return results;
    }

    public static string CleanRomTitle(string fileName)
    {
        var clean = Regex.Replace(fileName, @"\[.*?\]|\(.*?\)", "");
        clean = Regex.Replace(clean, @"[_-]+", " ");
        clean = Regex.Replace(clean, @"\s+v?\d+\.?\d*$", "", RegexOptions.IgnoreCase);
        clean = Regex.Replace(clean, @"\s+Rev\s+\d+$", "", RegexOptions.IgnoreCase);
        clean = Regex.Replace(clean, @"\s+", " ").Trim();
        return string.IsNullOrWhiteSpace(clean) ? fileName : clean;
    }

    public string GetPlatformFolder(GamePlatform platform)
    {
        return Path.Combine(_romRoots[0], PlatformCatalog.GetShortCode(platform));
    }

    public void EnsurePlatformFolders()
    {
        foreach (var platform in Enum.GetValues<GamePlatform>())
        {
            var folder = GetPlatformFolder(platform);
            Directory.CreateDirectory(folder);
        }
    }

    public Dictionary<GamePlatform, int> GetRomCountByPlatform()
    {
        var counts = new Dictionary<GamePlatform, int>();
        var allRoms = ScanAll();
        foreach (var platform in Enum.GetValues<GamePlatform>())
        {
            counts[platform] = allRoms.Count(r => r.Platform == platform);
        }
        return counts;
    }

    public static string FormatFileSize(long bytes)
    {
        string[] suffixes = { "o", "Ko", "Mo", "Go", "To" };
        int suffixIndex = 0;
        double size = bytes;
        while (size >= 1024 && suffixIndex < suffixes.Length - 1)
        {
            size /= 1024;
            suffixIndex++;
        }
        return $"{size:0.##} {suffixes[suffixIndex]}";
    }
}
