using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using AniGames.Core.Models;

namespace AniGames.Emulators;

/// <summary>État d'installation d'un émulateur.</summary>
public enum InstallState
{
    NotInstalled,
    Downloading,
    Extracting,
    Installed,
    Error
}

/// <summary>Informations sur l'état d'un émulateur.</summary>
public sealed class EmulatorInfo
{
    public required string Name { get; init; }
    public required GamePlatform Platform { get; init; }
    public required InstallState State { get; set; }
    public required string InstallPath { get; init; }
    public int DownloadProgress { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>Gestionnaire réel d'émulateurs - téléchargement, installation, lancement.</summary>
public sealed class RealEmulatorManager
{
    private readonly string _emulatorsRoot;
    private readonly Dictionary<GamePlatform, EmulatorInfo> _emulators = new();
    private readonly HttpClient _httpClient = new();
    private IntPtr _runningProcessHandle = IntPtr.Zero;

    public event EventHandler<EmulatorInfo>? StateChanged;

    public RealEmulatorManager(string emulatorsRootPath)
    {
        _emulatorsRoot = emulatorsRootPath;
        Directory.CreateDirectory(_emulatorsRoot);
        
        // Configure HttpClient avec User-Agent pour GitHub
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("AniGames/1.0");
        _httpClient.Timeout = TimeSpan.FromMinutes(10); // Timeout plus long pour les gros fichiers
        
        // Initialiser tous les émulateurs supportés
        foreach (var config in EmulatorCatalog.All)
        {
            var installPath = Path.Combine(_emulatorsRoot, config.Name);
            var info = new EmulatorInfo
            {
                Name = config.Name,
                Platform = config.Platform,
                State = IsInstalled(config) ? InstallState.Installed : InstallState.NotInstalled,
                InstallPath = installPath
            };
            _emulators[config.Platform] = info;
        }
    }

    public EmulatorInfo? GetInfo(GamePlatform platform)
    {
        return _emulators.TryGetValue(platform, out var info) ? info : null;
    }

    public IEnumerable<EmulatorInfo> GetAll() => _emulators.Values;

    private bool IsInstalled(EmulatorConfig config)
    {
        var dir = Path.Combine(_emulatorsRoot, config.Name);
        if (!Directory.Exists(dir)) return false;
        var exePath = Path.Combine(dir, config.ExecutablePath);
        if (File.Exists(exePath)) return true;
        return Directory.GetFiles(dir, config.ExecutablePath, SearchOption.AllDirectories).Any();
    }

    /// <summary>Télécharge et installe un émulateur.</summary>
    public async Task<bool> InstallAsync(GamePlatform platform, IProgress<int>? progress = null)
    {
        var config = EmulatorCatalog.GetForPlatform(platform);
        if (config == null) return false;

        if (!_emulators.TryGetValue(platform, out var info)) return false;

        try
        {
            info.State = InstallState.Downloading;
            info.DownloadProgress = 0;
            StateChanged?.Invoke(this, info);

            var installPath = Path.Combine(_emulatorsRoot, config.Name);
            Directory.CreateDirectory(installPath);

            // Utiliser l'API GitHub pour obtenir la dernière version
            string downloadUrl = config.DownloadUrl;
            
            // Pour Cemu, utiliser l'API GitHub pour obtenir la dernière version
            if (platform == GamePlatform.WiiU)
            {
                try
                {
                    var releaseJson = await _httpClient.GetStringAsync("https://api.github.com/repos/cemu-project/Cemu/releases/latest");
                    using var doc = System.Text.Json.JsonDocument.Parse(releaseJson);
                    var root = doc.RootElement;
                    
                    if (root.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                            var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                            
                            if (url != null && name != null && 
                                name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                                name.Contains("cemu", StringComparison.OrdinalIgnoreCase) &&
                                name.Contains("windows", StringComparison.OrdinalIgnoreCase))
                            {
                                downloadUrl = url;
                                System.Diagnostics.Debug.WriteLine($"[EMU] Trouvé Cemu: {name} - {url}");
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[EMU] Erreur API GitHub Cemu: {ex.Message}, utilisation URL par défaut");
                }
            }

            var ext = Path.GetExtension(downloadUrl);
            if (string.IsNullOrEmpty(ext) || (!ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".7z", StringComparison.OrdinalIgnoreCase)))
                ext = ".zip";
            
            var archivePath = Path.Combine(_emulatorsRoot, $"{config.Name}_temp{ext}");

            System.Diagnostics.Debug.WriteLine($"[EMU] Téléchargement depuis: {downloadUrl}");

            // Téléchargement
            using (var response = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                var totalBytes = response.Content.Headers.ContentLength ?? 0;
                
                using var contentStream = await response.Content.ReadAsStreamAsync();
                using var fileStream = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                
                var buffer = new byte[8192];
                long totalRead = 0;
                int bytesRead;
                
                while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    await fileStream.WriteAsync(buffer, 0, bytesRead);
                    totalRead += bytesRead;
                    
                    if (totalBytes > 0)
                    {
                        var percent = (int)((totalRead * 100) / totalBytes);
                        info.DownloadProgress = percent;
                        progress?.Report(percent);
                        StateChanged?.Invoke(this, info);
                    }
                }
            }

            System.Diagnostics.Debug.WriteLine($"[EMU] Téléchargement terminé: {archivePath}");

            // Extraction (.zip natif ou .7z / tar via bsdtar)
            info.State = InstallState.Extracting;
            StateChanged?.Invoke(this, info);

            ExtractArchive(archivePath, installPath);
            try { File.Delete(archivePath); } catch { }

            System.Diagnostics.Debug.WriteLine($"[EMU] Extraction terminée dans: {installPath}");

            // Auto-relocalisation : si l'exécutable est dans un sous-dossier extrait, aplanir vers installPath
            var exeFile = Directory.GetFiles(installPath, config.ExecutablePath, SearchOption.AllDirectories).FirstOrDefault();
            if (exeFile != null)
            {
                var exeDir = Path.GetDirectoryName(exeFile)!;
                System.Diagnostics.Debug.WriteLine($"[EMU] Exécutable trouvé: {exeFile}");
                
                if (!exeDir.Equals(installPath, StringComparison.OrdinalIgnoreCase))
                {
                    System.Diagnostics.Debug.WriteLine($"[EMU] Déplacement des fichiers de {exeDir} vers {installPath}");
                    foreach (var file in Directory.GetFiles(exeDir, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(exeDir, file);
                        var target = Path.Combine(installPath, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Move(file, target, true);
                    }
                    try { Directory.Delete(exeDir, true); } catch { }
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[EMU] ATTENTION: Exécutable {config.ExecutablePath} non trouvé!");
                info.State = InstallState.Error;
                info.ErrorMessage = $"Exécutable {config.ExecutablePath} introuvable dans l'archive";
                StateChanged?.Invoke(this, info);
                return false;
            }

            // Configuration automatique post-installation, terminée AVANT de
            // déclarer l'émulateur installé (évite le wizard au premier lancement).
            if (platform == GamePlatform.WiiU)
            {
                await ConfigureCemuAutomatic(installPath);
            }
            else if (platform == GamePlatform.ThreeDS)
            {
                var limeHost = new Lime3DSHost(installPath);
                await limeHost.ConfigureAsync();
            }

            info.State = InstallState.Installed;
            StateChanged?.Invoke(this, info);
            System.Diagnostics.Debug.WriteLine($"[EMU] Installation réussie!");
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[EMU] Erreur installation: {ex}");
            info.State = InstallState.Error;
            info.ErrorMessage = ex.Message;
            StateChanged?.Invoke(this, info);
            return false;
        }
    }

    private static void ExtractArchive(string archivePath, string destination)
    {
        Directory.CreateDirectory(destination);
        var ext = Path.GetExtension(archivePath).ToLowerInvariant();
        if (ext == ".zip")
        {
            try
            {
                ZipFile.ExtractToDirectory(archivePath, destination, true);
                return;
            }
            catch (Exception zipEx)
            {
                // bsdtar gère aussi le zip : on tente avant de déclarer l'échec.
                System.Diagnostics.Debug.WriteLine($"[EMU] ZipFile a échoué ({zipEx.Message}), tentative via tar.exe");
            }
        }

        // Pas de redirection des flux : un tampon plein bloquerait tar.exe (deadlock).
        var psi = new ProcessStartInfo
        {
            FileName = "tar.exe",
            Arguments = $"-xf \"{archivePath}\" -C \"{destination}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Impossible de démarrer tar.exe");
        if (!proc.WaitForExit(5 * 60 * 1000))
        {
            try { proc.Kill(); } catch { }
            throw new TimeoutException("L'extraction de l'archive a dépassé le délai imparti.");
        }
        if (proc.ExitCode != 0)
            throw new InvalidDataException($"Échec de l'extraction de l'archive (tar.exe, code {proc.ExitCode}).");
    }

    /// <summary>Lance un jeu en arrière-plan (caché, invisible).</summary>
    public bool LaunchGameBackground(Game game, string romPath)
    {
        var config = EmulatorCatalog.GetForPlatform(game.Platform);
        if (config == null) return false;

        if (!_emulators.TryGetValue(game.Platform, out var info)) return false;
        if (info.State != InstallState.Installed) return false;

        try
        {
            var exePath = Path.Combine(info.InstallPath, config.ExecutablePath);
            if (!File.Exists(exePath)) return false;

            var args = string.Format(config.CommandLineArgs, romPath);

            var si = new SHELLEXECUTEINFO();
            si.cbSize = Marshal.SizeOf(si);
            si.fMask = NativeMethods.SEE_MASK_FLAG_NO_UI | NativeMethods.SEE_MASK_NOCLOSEPROCESS;
            si.hwnd = IntPtr.Zero;
            si.lpVerb = "open";
            si.lpFile = exePath;
            si.lpParameters = args;
            si.lpDirectory = info.InstallPath;
            si.nShow = 0; // SW_HIDE — invisible, pas de flash
            si.hInstApp = IntPtr.Zero;

            bool result = NativeMethods.ShellExecuteEx(ref si);
            if (result && si.hProcess != IntPtr.Zero)
            {
                _runningProcessHandle = si.hProcess;
                try
                {
                    var pid = NativeMethods.GetProcessId(si.hProcess);
                    LaunchedProcess = Process.GetProcessById((int)pid);
                }
                catch
                {
                    LaunchedProcess = null;
                }
            }

            return result;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Processus émulateur réellement lancé par LaunchGameBackground (null si inconnu).</summary>
    public Process? LaunchedProcess { get; private set; }

    /// <summary>Met l'émulateur au premier plan (appelé après le loading).</summary>
    public void BringToFront()
    {
        var proc = LaunchedProcess;
        if (proc == null) return;

        // L'émulateur peut mettre plusieurs secondes à ouvrir sa fenêtre :
        // on patiente en arrière-plan sans bloquer le thread UI.
        Task.Run(() =>
        {
            for (var i = 0; i < 40; i++)
            {
                try
                {
                    proc.Refresh();
                    if (proc.HasExited) return;
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        NativeMethods.ShowWindow(proc.MainWindowHandle, 9); // SW_RESTORE
                        NativeMethods.SetForegroundWindow(proc.MainWindowHandle);
                        return;
                    }
                }
                catch
                {
                    return;
                }
                Thread.Sleep(500);
            }
        });
    }

    /// <summary>Termine le processus émulateur lancé (quitter le jeu pour de vrai).</summary>
    public void StopLaunched()
    {
        var proc = LaunchedProcess;
        LaunchedProcess = null;
        if (proc != null)
        {
            try
            {
                proc.Refresh();
                if (!proc.HasExited)
                {
                    proc.CloseMainWindow();
                    if (!proc.WaitForExit(5000))
                        proc.Kill();
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        if (_runningProcessHandle != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_runningProcessHandle);
            _runningProcessHandle = IntPtr.Zero;
        }
    }

    /// <summary>Désinstalle un émulateur.</summary>
    public bool Uninstall(GamePlatform platform)
    {
        if (!_emulators.TryGetValue(platform, out var info)) return false;

        try
        {
            if (Directory.Exists(info.InstallPath))
            {
                Directory.Delete(info.InstallPath, true);
            }

            info.State = InstallState.NotInstalled;
            info.DownloadProgress = 0;
            info.ErrorMessage = null;
            StateChanged?.Invoke(this, info);
            return true;
        }
        catch
        {
            return false;
        }
    }
    
    /// <summary>Configure Cemu automatiquement après installation (keys.txt + settings.xml).</summary>
    private async Task ConfigureCemuAutomatic(string cemuPath)
    {
        try
        {
            System.Diagnostics.Debug.WriteLine($"[CEMU-CONFIG] Configuration automatique dans: {cemuPath}");
            
            // 1. Télécharger les title keys depuis une source en ligne
            var keysPath = Path.Combine(cemuPath, "keys.txt");
            var titleKeysDownloaded = false;
            
            try
            {
                // Tenter de télécharger depuis plusieurs sources
                var sources = new[]
                {
                    "https://raw.githubusercontent.com/Decaf-Team/keys/main/keys.txt",
                    "https://titlekeys.ovh/txt"
                };
                
                foreach (var source in sources)
                {
                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"[CEMU-CONFIG] Téléchargement title keys depuis: {source}");
                        using var response = await _httpClient.GetAsync(source);
                        if (response.IsSuccessStatusCode)
                        {
                            var keys = await response.Content.ReadAsStringAsync();
                            if (!string.IsNullOrWhiteSpace(keys) && keys.Length > 100)
                            {
                                File.WriteAllText(keysPath, keys);
                                titleKeysDownloaded = true;
                                System.Diagnostics.Debug.WriteLine($"[CEMU-CONFIG] Title keys téléchargés avec succès!");
                                break;
                            }
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }
            }
            catch { }
            
            // Si le téléchargement échoue, on écrit uniquement un en-tête :
            // aucune clé n'est inventée (de fausses clés feraient échouer le
            // décryptage de toute façon).
            if (!titleKeysDownloaded)
            {
                System.Diagnostics.Debug.WriteLine("[CEMU-CONFIG] Téléchargement des clés impossible — keys.txt vide créé");
                File.WriteAllText(keysPath,
                    "# this file contains keys needed for decryption of disc file system data (WUD/WUX)\r\n" +
                    "# 1 key per line, any text after a '#' character is considered a comment\r\n" +
                    "# Ajoutez vos clés ici, une par ligne.\r\n");
            }
            
            // 2. Créer settings.xml pré-configuré pour éviter le wizard de première utilisation
            var settingsPath = Path.Combine(cemuPath, "settings.xml");
            var settingsXml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<content>
    <logflag>0</logflag>
    <advanced_ppc_logging>false</advanced_ppc_logging>
    <mlc_path/>
    <permanent_storage>true</permanent_storage>
    <language>1</language>
    <use_discord_presence>false</use_discord_presence>
    <fullscreen_menubar>false</fullscreen_menubar>
    <window_position>
        <x>-1</x>
        <y>-1</y>
    </window_position>
    <window_size>
        <width>1280</width>
        <height>720</height>
    </window_size>
    <open_pad>false</open_pad>
    <pad_position>
        <x>100</x>
        <y>100</y>
    </pad_position>
    <pad_size>
        <width>854</width>
        <height>480</height>
    </pad_size>
    <fullscreen>true</fullscreen>
    <console_language>1</console_language>
    <check_update>false</check_update>
    <save_screenshot>false</save_screenshot>
    <vk_warning>false</vk_warning>
    <gp_download>true</gp_download>
    <fullscreen_scaling>1</fullscreen_scaling>
    <graphic_api>1</graphic_api>
    <graphic_device>
        <name></name>
    </graphic_device>
    <vsync>0</vsync>
    <upscale_filter>0</upscale_filter>
    <downscale_filter>0</downscale_filter>
    <async_compile>true</async_compile>
    <Audio>
        <api>0</api>
        <delay>8</delay>
        <TVVolume>50</TVVolume>
        <PadVolume>0</PadVolume>
        <InputVolume>50</InputVolume>
    </Audio>
    <Account>
        <PersistentId>0x0</PersistentId>
    </Account>
    <debug>
        <CrashDump>1</CrashDump>
    </debug>
    <Overlay>
        <Position>0</Position>
        <TextColor>4294967295</TextColor>
        <TextScale>100</TextScale>
        <FPS>false</FPS>
        <DrawCalls>false</DrawCalls>
        <CPUUsage>false</CPUUsage>
        <CPUPerCoreUsage>false</CPUPerCoreUsage>
        <RAMUsage>false</RAMUsage>
        <VRAMUsage>false</VRAMUsage>
        <Debug>false</Debug>
    </Overlay>
</content>
";
            File.WriteAllText(settingsPath, settingsXml);
            System.Diagnostics.Debug.WriteLine($"[CEMU-CONFIG] settings.xml créé (plein écran, pas de popup, FPS cachés)");
            
            System.Diagnostics.Debug.WriteLine($"[CEMU-CONFIG] Configuration terminée avec succès!");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CEMU-CONFIG] Erreur configuration: {ex.Message}");
        }
    }
}


/// <summary>Méthodes natives Windows pour gérer les fenêtres et processus.</summary>
internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool CloseHandle(IntPtr hObject);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    internal static extern uint GetProcessId(IntPtr process);

    internal const uint SEE_MASK_FLAG_NO_UI = 0x00000400;
    internal const uint SEE_MASK_NOCLOSEPROCESS = 0x00000040;
    internal const int SW_SHOWNORMAL = 1;
    internal const int SW_SHOWMINNOACTIVE = 7;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}

[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
internal struct SHELLEXECUTEINFO
{
    public int cbSize;
    public uint fMask;
    public IntPtr hwnd;
    public string? lpVerb;
    public string? lpFile;
    public string? lpParameters;
    public string? lpDirectory;
    public int nShow;
    public IntPtr hInstApp;
    public IntPtr lpIDList;
    public string? lpClass;
    public IntPtr hkeyClass;
    public uint dwHotKey;
    public IntPtr hIcon;
    public IntPtr hProcess;
}
