using System.Diagnostics;
using BizHawk.Emulation.Common;

namespace AniGames.Emulators;

/// <summary>
/// Integration BizHawk dans AniGames.
/// BizHawk (github.com/TASEmulators/BizHawk) est un emulateur multi-consoles
/// ecrit entierement en C#. Les cores NES, SNES, GB, GBA, N64, PS1, etc.
/// tournent directement dans notre app - pas de fenetre separee.
/// </summary>
public sealed class BizHawkHost : IDisposable
{
    private IEmulator? _emu;
    private IVideoProvider? _video;
    private ISoundProvider? _sound;
    private CancellationTokenSource? _cts;
    private Task? _emuLoop;
    private readonly string _firmwareDir;
    private readonly string _saveRamDir;

    // Frame buffer pour le rendu WPF
    private int[]? _latestFrame;
    private int _frameWidth;
    private int _frameHeight;
    private readonly object _frameLock = new();

    // Audio buffer
    private short[]? _latestSamples;
    private int _sampleCount;

    // Input
    private readonly Dictionary<string, bool> _buttons = new();

    public event Action? EmulationStopped;
    public event Action? FrameReady;

    public bool IsRunning => _cts is { IsCancellationRequested: false };
    public string? SystemId => _emu?.SystemId;
    public int FrameCount => _emu?.Frame ?? 0;
    public int VideoWidth => _video?.BufferWidth ?? 0;
    public int VideoHeight => _video?.BufferHeight ?? 0;

    public BizHawkHost(string firmwareDir, string saveRamDir)
    {
        _firmwareDir = firmwareDir;
        _saveRamDir = saveRamDir;
        Directory.CreateDirectory(_firmwareDir);
        Directory.CreateDirectory(_saveRamDir);
    }

    /// <summary>Charge une ROM et demarre l'emulation.</summary>
    public bool LoadRom(string romPath, string? forcedSystemId = null)
    {
        if (!File.Exists(romPath)) return false;

        try
        {
            var romData = File.ReadAllBytes(romPath);
            var systemId = forcedSystemId ?? DetectSystem(romData, romPath);
            if (systemId == null)
            {
                Debug.WriteLine($"[BizHawk] Cannot detect system for: {romPath}");
                return false;
            }

            Debug.WriteLine($"[BizHawk] Loading ROM: {Path.GetFileName(romPath)} as {systemId}");

            // Creer CoreComm
            var comm = new CoreComm(
                showMessage: msg => Debug.WriteLine($"[BizHawk] Message: {msg}"),
                notifyMessage: (msg, dur) => Debug.WriteLine($"[BizHawk] Notify: {msg}"),
                coreFileProvider: new SimpleFileProvider(_firmwareDir, _saveRamDir),
                prefs: CoreComm.CorePreferencesFlags.None,
                oglProvider: new NullGLProvider()
            );

            // Creer GameInfo
            var gameInfo = new GameInfo
            {
                Name = Path.GetFileNameWithoutExtension(romPath),
                System = systemId,
                Hash = "",
                Region = "",
                Status = RomStatus.NotInDatabase,
            };

            // Creer le core selon le systeme
            _emu = CreateCore(systemId, comm, gameInfo, romData);
            if (_emu == null)
            {
                Debug.WriteLine($"[BizHawk] No core available for system: {systemId}");
                return false;
            }

            // Obtenir les services video et audio
            _video = _emu.ServiceProvider.GetService<IVideoProvider>();
            _sound = _emu.ServiceProvider.GetService<ISoundProvider>();

            Debug.WriteLine($"[BizHawk] Core loaded: {_emu.GetType().Name}, Video: {_video != null}, Audio: {_sound != null}");

            if (_video != null)
            {
                _frameWidth = _video.BufferWidth;
                _frameHeight = _video.BufferHeight;
            }

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BizHawk] LoadRom error: {ex.Message}");
            return false;
        }
    }

    /// <summary>Demarre la boucle d'emulation.</summary>
    public void StartEmulation()
    {
        if (_emu == null || _cts != null) return;

        _cts = new CancellationTokenSource();
        _emuLoop = Task.Run(() => EmulationLoop(_cts.Token));
        Debug.WriteLine("[BizHawk] Emulation started");
    }

    /// <summary>Arrete l'emulation.</summary>
    public void StopEmulation()
    {
        _cts?.Cancel();
        _emuLoop?.Wait(3000);
        _cts?.Dispose();
        _cts = null;
        _emuLoop = null;
    }

    /// <summary>Recupere la derniere frame video (ARGB int[]).</summary>
    public (int[] Buffer, int Width, int Height)? GetLatestFrame()
    {
        lock (_frameLock)
        {
            if (_latestFrame == null) return null;
            return (_latestFrame, _frameWidth, _frameHeight);
        }
    }

    /// <summary>Definit l'etat d'un bouton.</summary>
    public void SetButton(string buttonName, bool pressed)
    {
        lock (_buttons)
        {
            _buttons[buttonName] = pressed;
        }
    }

    /// <summary>Recupere les infos sur les boutons disponibles pour le core actuel.</summary>
    public IReadOnlyList<string> GetAvailableButtons()
    {
        if (_emu == null) return Array.Empty<string>();
        return _emu.ControllerDefinition.BoolButtons.ToList();
    }

    // ── Boucle d'emulation ──

    private void EmulationLoop(CancellationToken ct)
    {
        var controller = new SimpleController(_emu!.ControllerDefinition, _buttons);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Executer une frame
                _emu.FrameAdvance(controller, true, true);

                // Recuperer la video
                if (_video != null)
                {
                    var buf = _video.GetVideoBuffer();
                    var w = _video.BufferWidth;
                    var h = _video.BufferHeight;
                    var len = w * h;

                    lock (_frameLock)
                    {
                        if (_latestFrame == null || _latestFrame.Length != len)
                            _latestFrame = new int[len];
                        Array.Copy(buf, _latestFrame, len);
                        _frameWidth = w;
                        _frameHeight = h;
                    }

                    // Notifier le rendu WPF
                    FrameReady?.Invoke();
                }

                // Recuperer l'audio (pour usage futur)
                if (_sound != null)
                {
                    _sound.GetSamplesSync(out var samples, out var nsamp);
                    _latestSamples = samples;
                    _sampleCount = nsamp;
                    _sound.DiscardSamples();
                }

                // Timing simple : viser ~60fps
                Thread.Sleep(16);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[BizHawk] EmulationLoop error: {ex.Message}");
                break;
            }
        }

        Debug.WriteLine("[BizHawk] Emulation loop ended");
        EmulationStopped?.Invoke();
    }

    // ── Creation de core ──

    private IEmulator? CreateCore(string systemId, CoreComm comm, GameInfo game, byte[] rom)
    {
        try
        {
            // Utiliser le systeme de core de BizHawk
            // Chaque core a un attribut [CoreConstructor(VSystemID.Raw.XXX)]
            return systemId switch
            {
                "NES" => CreateNesCore(comm, game, rom),
                "GB" or "GBC" => CreateGbCore(comm, game, rom),
                "GBA" => CreateGbaCore(comm, game, rom),
                "SNES" => CreateSnesCore(comm, game, rom),
                "GEN" or "MD" => CreateGenesisCore(comm, game, rom),
                "PCE" or "PCECD" => CreatePceCore(comm, game, rom),
                "SMS" or "GG" => CreateSmsCore(comm, game, rom),
                "A26" => CreateAtari2600Core(comm, game, rom),
                "A78" => CreateAtari7800Core(comm, game, rom),
                "COLV" => CreateColecoCore(comm, game, rom),
                "INTV" => CreateIntellivisionCore(comm, game, rom),
                "VEC" => CreateVectrexCore(comm, game, rom),
                "WSWAN" or "WSWANC" => CreateWonderSwanCore(comm, game, rom),
                "NGP" or "NGPC" => CreateNeoGeoPocketCore(comm, game, rom),
                "TI83" => CreateTI83Core(comm, game, rom),
                _ => null
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BizHawk] CreateCore error for {systemId}: {ex.Message}");
            return null;
        }
    }

    private IEmulator? CreateNesCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("NES");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateGbCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        // Gambatte ou GBHawk
        var coreType = FindCoreType("Gambatte") ?? FindCoreType("GBHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateGbaCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("mGBA");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateSnesCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("SNES");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateGenesisCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("Genplusgx");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreatePceCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("PCEHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateSmsCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("SMSHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateAtari2600Core(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("Atari2600Hawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateAtari7800Core(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("A78Hawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateColecoCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("ColecoHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateIntellivisionCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("IntelliHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateVectrexCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("VectrexHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateWonderSwanCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("CygneHawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateNeoGeoPocketCore(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("NeoGeoPort");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private IEmulator? CreateTI83Core(CoreComm comm, GameInfo game, byte[] rom)
    {
        var coreType = FindCoreType("TI83Hawk");
        if (coreType == null) return null;
        return (IEmulator)Activator.CreateInstance(coreType, comm, game, rom, null, null)!;
    }

    private static Type? FindCoreType(string nameHint)
    {
        var asm = typeof(IEmulator).Assembly;
        // Chercher dans Emulation.Cores aussi
        var coresAsm = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "BizHawk.Emulation.Cores");
        
        var searchAsms = new[] { asm, coresAsm }.Where(a => a != null).ToArray();
        
        foreach (var a in searchAsms)
        {
            var type = a!.GetTypes().FirstOrDefault(t =>
                !t.IsAbstract && typeof(IEmulator).IsAssignableFrom(t) &&
                t.Name.Contains(nameHint, StringComparison.OrdinalIgnoreCase));
            if (type != null) return type;
        }
        return null;
    }

    // ── Detection de systeme ──

    private static string? DetectSystem(byte[] romData, string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".nes" or ".unf" => "NES",
            ".smc" or ".sfc" or ".swc" => "SNES",
            ".gb" => "GB",
            ".gbc" => "GBC",
            ".gba" => "GBA",
            ".gen" or ".md" or ".bin" or ".smd" => "GEN",
            ".pce" => "PCE",
            ".sms" => "SMS",
            ".gg" => "GG",
            ".a26" => "A26",
            ".a78" => "A78",
            ".col" => "COLV",
            ".int" or ".intv" => "INTV",
            ".vec" => "VEC",
            ".ws" => "WSWAN",
            ".wsc" => "WSWANC",
            ".ngp" => "NGP",
            ".ngc" => "NGPC",
            ".ti83" => "TI83",
            _ => DetectByHeader(romData)
        };
    }

    private static string? DetectByHeader(byte[] data)
    {
        if (data.Length < 4) return null;
        
        // NES: "NES\x1A"
        if (data[0] == 0x4E && data[1] == 0x45 && data[2] == 0x53 && data[3] == 0x1A)
            return "NES";
        
        // SNES: header a offset 0x7FC0 = "SNES" ou autres signatures
        if (data.Length > 0x8000 && data.Length < 0x100000)
            return "SNES";
        
        // GB: Nintendo logo a 0x104
        if (data.Length > 0x150 && data[0x104] == 0xCE && data[0x105] == 0xED)
            return "GB";
        
        return null;
    }

    public void Dispose()
    {
        StopEmulation();
        _emu?.Dispose();
        _emu = null;
    }

    // ── Classes internes ──

    /// <summary>Implementation simple de IController pour passer l'input au core.</summary>
    private class SimpleController : IController
    {
        private readonly ControllerDefinition _definition;
        private readonly Dictionary<string, bool> _buttons;

        public SimpleController(ControllerDefinition definition, Dictionary<string, bool> buttons)
        {
            _definition = definition;
            _buttons = buttons;
        }

        public ControllerDefinition Definition => _definition;

        public bool IsPressed(string button)
        {
            lock (_buttons)
            {
                return _buttons.TryGetValue(button, out var v) && v;
            }
        }

        // Stub pour les axes (pas utilise pour les consoles retro)
        public int GetAxis(string name) => 0;
        public int AxisValue(string name) => 0;
        public IReadOnlyCollection<(string Name, int Strength)> GetHapticsSnapshot() => Array.Empty<(string, int)>();
        public void SetHapticChannelStrength(string name, int strength) { }
        public IController Clone() => this;
    }

    /// <summary>Fournisseur de fichiers simple pour le firmware/BIOS.</summary>
    private class SimpleFileProvider : ICoreFileProvider
    {
        private readonly string _firmwareDir;
        private readonly string _saveRamDir;

        public SimpleFileProvider(string firmwareDir, string saveRamDir)
        {
            _firmwareDir = firmwareDir;
            _saveRamDir = saveRamDir;
        }

        public string GetRetroSaveRAMDirectory(string corePath) => _saveRamDir;
        public string GetRetroSystemPath(string corePath) => _firmwareDir;
        public string GetUserPath(string sysID, bool temp) => temp
            ? Path.GetTempPath()
            : Path.Combine(_saveRamDir, sysID);

        public byte[]? GetFirmware(FirmwareID id, string? msg = null)
        {
            var path = Path.Combine(_firmwareDir, $"{id.System}_{id.Firmware}");
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public byte[] GetFirmwareOrThrow(FirmwareID id, string? msg = null)
        {
            return GetFirmware(id, msg) ?? throw new MissingFirmwareException(msg ?? $"Missing firmware: {id}");
        }

        public (byte[] FW, GameInfo Game) GetFirmwareWithGameInfoOrThrow(FirmwareID id, string? msg = null)
        {
            var fw = GetFirmwareOrThrow(id, msg);
            return (fw, GameInfo.NullInstance);
        }
    }

    /// <summary>Provider OpenGL null (pas besoin pour les cores software).</summary>
    private class NullGLProvider : IOpenGLProvider
    {
        public IntPtr CreateGLContext() => IntPtr.Zero;
        public void DestroyGLContext(IntPtr ctx) { }
        public void MakeCurrent(IntPtr ctx) { }
        public IntPtr GetProcAddress(string name) => IntPtr.Zero;
        public bool HasContext => false;
        public bool SupportsGLVersion(int major, int minor) => false;
        public object RequestGLContext(int major, int minor, bool coreProfile) => new object();
        public void ReleaseGLContext(object context) { }
        public void ActivateGLContext(object context) { }
        public void DeactivateGLContext() { }
        public IntPtr GetGLProcAddress(string? proc) => IntPtr.Zero;
    }
}
