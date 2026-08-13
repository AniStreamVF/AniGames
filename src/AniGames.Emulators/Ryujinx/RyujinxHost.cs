using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using LibHac.Tools.FsSystem;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Ryujinx.Audio.Integration;
using Ryujinx.Common.Configuration;
using Ryujinx.Common.Configuration.Hid;
using Ryujinx.Common.Configuration.Hid.Controller;
using Ryujinx.Common.Configuration.Multiplayer;
using Ryujinx.Common.GraphicsDriver;
using Ryujinx.Common.Logging;
using Ryujinx.Cpu;
using Ryujinx.Graphics.GAL;
using Ryujinx.Graphics.Gpu;
using Ryujinx.Graphics.OpenGL;
using Ryujinx.HLE;
using Ryujinx.HLE.FileSystem;
using Ryujinx.HLE.HOS;
using Ryujinx.HLE.HOS.Services.Account.Acc;
using Ryujinx.HLE.HOS.SystemState;
using Ryujinx.Input;
using Ryujinx.Input.HLE;
using ConfigStickInputId = Ryujinx.Common.Configuration.Hid.Controller.StickInputId;

namespace AniGames.Emulators.Ryujinx;

/// <summary>
/// Un frame de video capture depuis la console Switch emulee.
/// Data est en RGBA8 ou BGRA8 (voir IsBgra), non compresse.
/// </summary>
public readonly struct RyujinxVideoFrame
{
    public int Width { get; }
    public int Height { get; }
    public bool IsBgra { get; }
    public byte[] Data { get; }

    public RyujinxVideoFrame(int width, int height, bool isBgra, byte[] data)
    {
        Width = width;
        Height = height;
        IsBgra = isBgra;
        Data = data;
    }
}

/// <summary>
/// Host qui embarque le coeur Ryujinx (l'emulateur Switch) directement dans
/// AniGames - pas de fenetre externe. Le coeur est compile depuis les sources
/// MIT de Ryujinx (lib/ryujinx-src) et reference via lib/Ryujinx.
///
/// Rendering : backend OpenGL (contexte GL cree en cachette via SDL2), chaque
/// frame du jeu est lue dans le framebuffer et exposee via FrameAvailable.
/// Audio : le flot PCM16 est intercepte et expose via ReadAudioSamples.
/// Input : manettes virtuelles programmables (VirtualGamepad) injectees
/// directement dans le service Hid de la console.
/// </summary>
public sealed class RyujinxHost : IDisposable
{
    public const int MaxPads = 8;

    public event Action<RyujinxVideoFrame>? FrameAvailable;
    public event Action<float, float, uint>? RumbleRequested;
    public event Action<string>? LogMessage;

    private readonly string _dataDir;

    private VirtualFileSystem _vfs = null!;
    private LibHacHorizonManager _horizon = null!;
    private ContentManager _contentManager = null!;
    private AccountManager _accountManager = null!;
    private UserChannelPersistence _userChannelPersistence = null!;
    private InputManager _inputManager = null!;
    private NpadManager _npadManager = null!;

    private OpenGLRenderer _renderer = null!;
    private EmbeddedAudioDriver _audio = null!;
    private Switch _device = null!;
    private VirtualGamepadDriver _virtualDriver = null!;

    private Thread? _emuThread;
    private CancellationTokenSource? _cts;
    private readonly ManualResetEventSlim _gpuStartedEvent = new(false);
    private readonly ManualResetEventSlim _gpuDoneEvent = new(false);

    private IntPtr _renderWindow;
    private IntPtr _renderContext;
    private IntPtr _backgroundWindow;
    private IntPtr _backgroundContext;
    private HiddenOpenglContext? _glContext;

    public bool IsRunning => _cts is { IsCancellationRequested: false };
    public string? LoadedRomPath { get; private set; }
    public string? LoadedResultMessage { get; private set; }

    public RyujinxHost(string dataDir)
    {
        _dataDir = dataDir;
    }

    public VirtualGamepad? GetPad(int playerIndex)
    {
        return _virtualDriver?.GetPad(playerIndex);
    }

    /// <summary>
    /// Lit jusqu'a <paramref name="maxBytes"/> octets de PCM16 stereo depuis le
    /// flot audio de la console. Retourne le nombre d'octets lus (0 si rien).
    /// </summary>
    public int ReadAudioSamples(byte[] dest, int offset, int maxBytes)
    {
        return _audio?.ReadSamples(dest, offset, maxBytes) ?? 0;
    }

    public int AudioSamplesAvailable => _audio?.AvailableSamplesBytes ?? 0;
    public uint AudioSampleRate => _audio?.SampleRate ?? 48000u;
    public int AudioChannelCount => (int)(_audio?.ChannelCount ?? 2u);

    /// <summary>
    /// Demarre la console et charge le jeu. Retourne false + un message si le
    /// chargement echoue. Si <paramref name="runOnCallingThread"/> est vrai,
    /// toute l'emulation (y compris la boucle) s'execute sur le thread appelant
    /// (profil le plus proche du headless officiel).
    /// </summary>
    public bool Start(string romPath, out string? error, bool runOnCallingThread = false)
    {
        error = null;

        try
        {
            bool skipAll = Environment.GetEnvironmentVariable("ANIGAMES_SKIP_ALL") == "1";
            if (!skipAll)
            {
                SetupLogging();
                Trace("Start:SetupLogging done");
                AppDataManager.Initialize(_dataDir);
                _vfs = VirtualFileSystem.CreateInstance();
                bool skipLibHac = Environment.GetEnvironmentVariable("ANIGAMES_SKIP_LIBHAC") == "1";
                _horizon = new LibHacHorizonManager();
                Trace("Start:libhac horizon created");
                if (!skipLibHac)
                {
                    _horizon.InitializeFsServer(_vfs);
                    _horizon.InitializeSystemClients();
                }
                Trace("Start:libhac servers init done (skip=" + skipLibHac + ")");

                _contentManager = new ContentManager(_vfs);
                _accountManager = new AccountManager(_horizon.RyujinxClient, null);
                _userChannelPersistence = new UserChannelPersistence();
                Trace("Start:managers done");

                GraphicsConfig.EnableShaderCache = true;
                GraphicsConfig.EnableMacroHLE = false;
                GraphicsConfig.ResScale = 1.0f;
                GraphicsConfig.MaxAnisotropy = 16.0f;
                GraphicsConfig.EnableTextureRecompression = false;

                DriverUtilities.InitDriverConfig(false);
                Trace("Start:driver config done");

                _virtualDriver = new VirtualGamepadDriver();
                _inputManager = new InputManager(_virtualDriver, _virtualDriver);
                Trace("Start:input done");
            }
            else
            {
                Trace("Start:SKIP_ALL - rien avant GL");
            }

            // Contexte OpenGL cree AVANT le Switch, comme le fait le headless
            // officiel (le constructeur du GPU/des services s'y attend).
            _renderer = new OpenGLRenderer();
            _renderer.ScreenCaptured += OnScreenCaptured;
            Trace("Start:renderer created (GL context cree cote emu thread)");

            _audio = new EmbeddedAudioDriver();

            var configuration = new HLEConfiguration(
                _vfs,
                _horizon,
                _contentManager,
                _accountManager,
                _userChannelPersistence,
                _renderer,
                _audio,
                MemoryConfiguration.MemoryConfiguration4GiB,
                new EmbeddedHostUi(),
                SystemLanguage.AmericanEnglish,
                RegionCode.USA,
                enableVsync: true,
                enableDockedMode: true,
                enablePtc: true,
                enableInternetAccess: false,
                fsIntegrityCheckLevel: IntegrityCheckLevel.None,
                fsGlobalAccessLogMode: 0,
                systemTimeOffset: 0,
                timeZone: "UTC",
                memoryManagerMode: MemoryManagerMode.HostMapped,
                ignoreMissingServices: false,
                aspectRatio: AspectRatio.Fixed16x9,
                audioVolume: 1.0f,
                useHypervisor: true,
                multiplayerLanInterfaceId: string.Empty,
                multiplayerMode: MultiplayerMode.Disabled);

            _device = new Switch(configuration);
            Trace("Start:Switch created");

            _npadManager = _inputManager.CreateNpadManager();
            _npadManager.Initialize(_device, BuildDefaultPadConfigs(), false, false);
            Trace("Start:npad init done");

            LoadedRomPath = romPath;
            _cts = new CancellationTokenSource();

            if (runOnCallingThread)
            {
                // Tout sur le thread appelant (comme le headless officiel).
                Trace("Start:running emulation on calling thread");
                RunEmulation(romPath);
                Trace("Start:emulation exited");
                return true;
            }

            _emuThread = new Thread(() => RunEmulation(romPath))
            {
                Name = "AniGames.Ryujinx",
                IsBackground = true,
            };
            _emuThread.Start();

            // "Prêt à rendre" : le thread GPU a démarré (contexte GL bindé).
            // Échec = timeout (pilote OpenGL 3.3+ manquant) ou thread terminé.
            int ready = WaitHandle.WaitAny(new[]
            {
                _gpuStartedEvent.WaitHandle,
                _gpuDoneEvent.WaitHandle
            }, TimeSpan.FromSeconds(30));

            if (ready == WaitHandle.WaitTimeout)
            {
                error = "Le thread de rendu n'a pas demarre (pilote graphique incompatible avec OpenGL 3.3+ ?)";
                return false;
            }

            // Le thread émulation s'est terminé AVANT de rendre : échec de chargement.
            if (ready == 1 || LoadedResultMessage != null)
            {
                error = LoadedResultMessage ?? "Le cœur de l'émulateur s'est arrêté au démarrage.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Dispose();
            return false;
        }
    }

    private List<InputConfig> BuildDefaultPadConfigs()
    {
        var configs = new List<InputConfig>();

        for (int i = 0; i < MaxPads; i++)
        {
            configs.Add(new StandardControllerInputConfig
            {
                Version = InputConfig.CurrentVersion,
                Backend = InputBackendType.GamepadSDL2,
                Id = VirtualGamepadDriver.GetPadId(i),
                ControllerType = ControllerType.JoyconPair,
                DeadzoneLeft = 0.1f,
                DeadzoneRight = 0.1f,
                RangeLeft = 1.0f,
                RangeRight = 1.0f,
                TriggerThreshold = 0.5f,
                LeftJoycon = new LeftJoyconCommonConfig<GamepadInputId>
                {
                    DpadUp = GamepadInputId.DpadUp,
                    DpadDown = GamepadInputId.DpadDown,
                    DpadLeft = GamepadInputId.DpadLeft,
                    DpadRight = GamepadInputId.DpadRight,
                    ButtonMinus = GamepadInputId.Minus,
                    ButtonL = GamepadInputId.LeftShoulder,
                    ButtonZl = GamepadInputId.LeftTrigger,
                    ButtonSl = GamepadInputId.Unbound,
                    ButtonSr = GamepadInputId.Unbound,
                },
                LeftJoyconStick = new JoyconConfigControllerStick<GamepadInputId, ConfigStickInputId>
                {
                    Joystick = ConfigStickInputId.Left,
                    StickButton = GamepadInputId.LeftStick,
                    InvertStickX = false,
                    InvertStickY = false,
                    Rotate90CW = false,
                },
                RightJoycon = new RightJoyconCommonConfig<GamepadInputId>
                {
                    ButtonA = GamepadInputId.A,
                    ButtonB = GamepadInputId.B,
                    ButtonX = GamepadInputId.X,
                    ButtonY = GamepadInputId.Y,
                    ButtonPlus = GamepadInputId.Plus,
                    ButtonR = GamepadInputId.RightShoulder,
                    ButtonZr = GamepadInputId.RightTrigger,
                    ButtonSl = GamepadInputId.Unbound,
                    ButtonSr = GamepadInputId.Unbound,
                },
                RightJoyconStick = new JoyconConfigControllerStick<GamepadInputId, ConfigStickInputId>
                {
                    Joystick = ConfigStickInputId.Right,
                    StickButton = GamepadInputId.RightStick,
                    InvertStickX = false,
                    InvertStickY = false,
                    Rotate90CW = false,
                },
            });
        }

        return configs;
    }

    private void SetupLogging()
    {
        Logger.SetEnable(LogLevel.Info, true);
        Logger.SetEnable(LogLevel.Warning, true);
        Logger.SetEnable(LogLevel.Error, true);
        Logger.SetEnable(LogLevel.Guest, false);
        Logger.SetEnable(LogLevel.Stub, false);
        Logger.SetEnable(LogLevel.Debug, false);
        Logger.SetEnable(LogLevel.Trace, false);
        Logger.SetEnable(LogLevel.AccessLog, false);

        Logger.AddTarget(new AniGamesLogTarget(LogMessage));
    }

    private void Trace(string message)
    {
        LogMessage?.Invoke("[trace] " + message);
    }

    private void RunEmulation(string romPath)
    {
        try
        {
            // Contexte GL cree sur le thread d'emulation (comportement d'origine :
            // le main thread de l'app ne doit pas creer de fenetre SDL cachee).
            Trace("Emu:creating GL context");
            _glContext = CreateHiddenOpenglContext(out _renderContext, out _renderWindow, out _backgroundContext, out _backgroundWindow);
            Trace("Emu:GL context created");

            if (!LoadRom(romPath))
            {
                _gpuDoneEvent.Set();
                return;
            }
            Trace("Emu:rom loaded");

            _renderer.Initialize(GraphicsDebugLevel.None);
            Trace("Emu:renderer initialized");
            _renderer.Window.SetSize(1280, 720);

            Trace("Emu:starting gpu loop");
            RunGpuLoop();
            Trace("Emu:gpu loop exited");
        }
        catch (Exception ex)
        {
            LoadedResultMessage = ex.Message;
        }
        finally
        {
            _gpuDoneEvent.Set();
            _cts?.Cancel();
        }
    }

    private bool LoadRom(string romPath)
    {
        {
            var firmware = _contentManager.GetCurrentFirmwareVersion();
            LogMessage?.Invoke(firmware == null
                ? "Ryujinx: no firmware installed, some games may fail to boot"
                : $"Ryujinx: firmware {firmware.VersionString} found");
        }

        string ext = Path.GetExtension(romPath).ToLowerInvariant();
        bool ok;

        try
        {
            switch (ext)
            {
                case ".xci":
                    ok = _device.LoadXci(romPath);
                    LogMessage?.Invoke(ok ? "Ryujinx: XCI loaded" : "Ryujinx: failed to load XCI");
                    break;
                case ".nsp":
                case ".pfs0":
                    ok = _device.LoadNsp(romPath);
                    LogMessage?.Invoke(ok ? "Ryujinx: NSP loaded" : "Ryujinx: failed to load NSP");
                    break;
                case ".nca":
                    ok = _device.LoadNca(romPath);
                    LogMessage?.Invoke(ok ? "Ryujinx: NCA loaded" : "Ryujinx: failed to load NCA");
                    break;
                default:
                    ok = _device.LoadProgram(romPath);
                    LogMessage?.Invoke(ok ? "Ryujinx: homebrew loaded" : "Ryujinx: failed to load homebrew");
                    break;
            }
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"Ryujinx: load error: {ex.Message}");
            ok = false;
        }

        if (!ok)
        {
            LoadedResultMessage = $"Impossible de charger la ROM '{Path.GetFileName(romPath)}' (clés système ou fichier invalide ?)";
        }

        return ok;
    }

    private void RunGpuLoop()
    {
        _device.Gpu.Renderer.RunLoop(() =>
        {
            _device.Gpu.SetGpuThread();
            _gpuStartedEvent.Set();
            _device.Gpu.InitializeShaderCache(_cts!.Token);

            while (_cts is { IsCancellationRequested: false })
            {
                if (_device.WaitFifo())
                {
                    _device.ProcessFrame();
                }

                while (_device.ConsumeFrameAvailable())
                {
                    _renderer.Screenshot();
                    _device.PresentFrame(() => MiniSdl.SwapWindow(_renderWindow));
                }

                _npadManager.Update(AspectRatioToFloat(_device.Configuration.AspectRatio));

                Thread.Sleep(1);
            }

            _gpuDoneEvent.Set();
        });
    }

    private static float AspectRatioToFloat(AspectRatio aspectRatio)
    {
        return aspectRatio switch
        {
            AspectRatio.Fixed4x3 => 4.0f / 3.0f,
            AspectRatio.Fixed16x10 => 16.0f / 10.0f,
            AspectRatio.Fixed21x9 => 21.0f / 9.0f,
            AspectRatio.Fixed32x9 => 32.0f / 9.0f,
            AspectRatio.Stretched => 1.0f,
            _ => 16.0f / 9.0f,
        };
    }

    private void OnScreenCaptured(object? sender, ScreenCaptureImageInfo info)
    {
        if (info.Data is { Length: > 0 })
        {
            FrameAvailable?.Invoke(new RyujinxVideoFrame(info.Width, info.Height, info.IsBgra, info.Data));
        }
    }

    private HiddenOpenglContext CreateHiddenOpenglContext(out IntPtr mainContext, out IntPtr mainWindow, out IntPtr bgContext, out IntPtr bgWindow)
    {
        MiniSdl.Init(MiniSdl.InitVideo | MiniSdl.InitAudio | MiniSdl.InitEvents | MiniSdl.InitJoystick | MiniSdl.InitGameController);
        Trace("GL:SDL_Init ok");

        SetupOpenGlAttributes(shared: false);
        mainWindow = MiniSdl.CreateWindow("AniGames Ryujinx", MiniSdl.WindowPosUndefined, MiniSdl.WindowPosUndefined,
            1280, 720, MiniSdl.WindowOpenGl | MiniSdl.WindowHidden);
        if (mainWindow == IntPtr.Zero)
        {
            throw new InvalidOperationException($"SDL_CreateWindow failed: {MiniSdl.GetError()}");
        }
        Trace("GL:window ok");

        mainContext = MiniSdl.CreateGlContext(mainWindow);
        if (mainContext == IntPtr.Zero)
        {
            MiniSdl.DestroyWindow(mainWindow);
            throw new InvalidOperationException($"SDL_GL_CreateContext failed: {MiniSdl.GetError()}");
        }
        Trace("GL:main context ok");

        SetupOpenGlAttributes(shared: true);
        bgWindow = MiniSdl.CreateWindow("AniGames Ryujinx BG", 0, 0, 1, 1, MiniSdl.WindowOpenGl | MiniSdl.WindowHidden);
        if (bgWindow == IntPtr.Zero)
        {
            MiniSdl.DeleteGlContext(mainContext);
            MiniSdl.DestroyWindow(mainWindow);
            throw new InvalidOperationException($"SDL_CreateWindow (background) failed: {MiniSdl.GetError()}");
        }
        Trace("GL:bg window ok");

        bgContext = MiniSdl.CreateGlContext(bgWindow);
        MiniSdl.SetGlAttribute(MiniSdl.GlAttrShareWithCurrentContext, 0);

        if (bgContext == IntPtr.Zero)
        {
            MiniSdl.DestroyWindow(bgWindow);
            MiniSdl.DeleteGlContext(mainContext);
            MiniSdl.DestroyWindow(mainWindow);
            throw new InvalidOperationException($"SDL_GL_CreateContext (background) failed: {MiniSdl.GetError()}");
        }
        Trace("GL:bg context ok");

        if (MiniSdl.MakeCurrent(mainWindow, mainContext) != 0)
        {
            throw new InvalidOperationException($"SDL_GL_MakeCurrent failed: {MiniSdl.GetError()}");
        }
        Trace("GL:makecurrent ok");

        GL.LoadBindings(new SdlBindingsContext());
        Trace("GL:bindings ok");

        _renderer.InitializeBackgroundContext(new SdlSharedContext(bgContext, bgWindow));
        Trace("GL:bg context initialized");

        GL.ClearColor(0.0f, 0.0f, 0.0f, 1.0f);
        GL.Clear(ClearBufferMask.ColorBufferBit);
        Trace("GL:clear ok");
        MiniSdl.SwapWindow(mainWindow);
        Trace("GL:swap ok");

        return new HiddenOpenglContext(mainContext, mainWindow, bgContext, bgWindow);
    }

    private static void SetupOpenGlAttributes(bool shared)
    {
        if (MiniSdl.SetGlAttribute(MiniSdl.GlAttrContextMajorVersion, 3) < 0) { ThrowSdl(); }
        if (MiniSdl.SetGlAttribute(MiniSdl.GlAttrContextMinorVersion, 3) < 0) { ThrowSdl(); }
        if (MiniSdl.SetGlAttribute(MiniSdl.GlAttrContextProfileMask, MiniSdl.GlProfileCompatibility) < 0) { ThrowSdl(); }
        if (MiniSdl.SetGlAttribute(MiniSdl.GlAttrShareWithCurrentContext, shared ? 1 : 0) < 0) { ThrowSdl(); }
    }

    private static void ThrowSdl()
    {
        throw new InvalidOperationException($"SDL_GL_SetAttribute failed: {MiniSdl.GetError()}");
    }

    public void Stop()
    {
        _cts?.Cancel();
        _emuThread?.Join(TimeSpan.FromSeconds(5));

        lock (this)
        {
            _device?.Dispose();
        }
    }

    public void Dispose()
    {
        Stop();
        _gpuStartedEvent.Dispose();
        _gpuDoneEvent.Dispose();
        _npadManager?.Dispose();
        _inputManager?.Dispose();
        _glContext?.Dispose();
        _glContext = null;
    }

    private sealed class SdlBindingsContext : IBindingsContext
    {
        public IntPtr GetProcAddress(string procName)
        {
            return MiniSdl.GetGlProcAddress(procName);
        }
    }

    private sealed class SdlSharedContext : IOpenGLContext
    {
        private readonly IntPtr _context;
        private readonly IntPtr _window;

        public SdlSharedContext(IntPtr context, IntPtr window)
        {
            _context = context;
            _window = window;
        }

        public void MakeCurrent()
        {
            if (MiniSdl.GetCurrentGlContext() != _context)
            {
                MiniSdl.MakeCurrent(_window, _context);
            }
        }

        public bool HasContext()
        {
            return MiniSdl.GetCurrentGlContext() != IntPtr.Zero;
        }

        public void Dispose()
        {
            MiniSdl.DeleteGlContext(_context);
            MiniSdl.DestroyWindow(_window);
        }
    }

    private sealed class HiddenOpenglContext : IDisposable
    {
        private readonly IntPtr _mainContext;
        private readonly IntPtr _mainWindow;
        private readonly IntPtr _bgContext;
        private readonly IntPtr _bgWindow;
        private bool _disposed;

        public HiddenOpenglContext(IntPtr mainContext, IntPtr mainWindow, IntPtr bgContext, IntPtr bgWindow)
        {
            _mainContext = mainContext;
            _mainWindow = mainWindow;
            _bgContext = bgContext;
            _bgWindow = bgWindow;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_bgContext != IntPtr.Zero)
            {
                MiniSdl.DeleteGlContext(_bgContext);
            }

            if (_bgWindow != IntPtr.Zero)
            {
                MiniSdl.DestroyWindow(_bgWindow);
            }

            if (_mainContext != IntPtr.Zero)
            {
                MiniSdl.DeleteGlContext(_mainContext);
            }

            if (_mainWindow != IntPtr.Zero)
            {
                MiniSdl.DestroyWindow(_mainWindow);
            }
        }
    }
}

/// <summary>
/// Petites bindings SDL2 (P/Invoke direct) utilisees uniquement pour creer un
/// contexte OpenGL cache - aucune fenetre visible. Evite de dependre du
/// paquet SDL2-CS (conflit de versions entre BizHawk et Ryujinx).
/// </summary>
internal static class MiniSdl
{
    public const uint InitAudio = 0x00000010;
    public const uint InitVideo = 0x00000020;
    public const uint InitJoystick = 0x00000200;
    public const uint InitGameController = 0x00002000;
    public const uint InitEvents = 0x00004000;

    public const int WindowPosUndefined = 0x1FFF0000;

    public const int WindowOpenGl = 0x00000002;
    public const int WindowHidden = 0x00000008;

    public const int GlAttrContextMajorVersion = 12;
    public const int GlAttrContextMinorVersion = 13;
    public const int GlAttrContextFlags = 15;
    public const int GlAttrContextProfileMask = 16;
    public const int GlAttrShareWithCurrentContext = 17;

    public const int GlProfileCore = 1;
    public const int GlProfileCompatibility = 2;

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SDL_Init(uint flags);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_Quit();

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_CreateWindow(string title, int x, int y, int w, int h, int flags);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_DestroyWindow(IntPtr window);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SDL_GL_SetAttribute(int attr, int value);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_GL_CreateContext(IntPtr window);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_GL_DeleteContext(IntPtr context);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SDL_GL_MakeCurrent(IntPtr window, IntPtr context);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_GL_GetCurrentContext();

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_GL_SwapWindow(IntPtr window);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_GL_GetProcAddress(string proc);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern string SDL_GetError();

    public static void Init(uint flags)
    {
        if (SDL_Init(flags) != 0)
        {
            throw new InvalidOperationException($"SDL2 initialization failed with error \"{SDL_GetError()}\"");
        }
    }

    public static IntPtr CreateWindow(string title, int x, int y, int w, int h, int flags)
    {
        return SDL_CreateWindow(title, x, y, w, h, flags);
    }

    public static void DestroyWindow(IntPtr window)
    {
        SDL_DestroyWindow(window);
    }

    public static int SetGlAttribute(int attr, int value)
    {
        return SDL_GL_SetAttribute(attr, value);
    }

    public static IntPtr CreateGlContext(IntPtr window)
    {
        return SDL_GL_CreateContext(window);
    }

    public static void DeleteGlContext(IntPtr context)
    {
        SDL_GL_DeleteContext(context);
    }

    public static int MakeCurrent(IntPtr window, IntPtr context)
    {
        return SDL_GL_MakeCurrent(window, context);
    }

    public static IntPtr GetCurrentGlContext()
    {
        return SDL_GL_GetCurrentContext();
    }

    public static void SwapWindow(IntPtr window)
    {
        SDL_GL_SwapWindow(window);
    }

    public static IntPtr GetGlProcAddress(string proc)
    {
        return SDL_GL_GetProcAddress(proc);
    }

    public static string GetError()
    {
        return SDL_GetError();
    }
}