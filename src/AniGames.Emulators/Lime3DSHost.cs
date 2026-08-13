using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AniGames.Emulators;

/// <summary>
/// Heberge Lime3DS/Azahar dans notre app : lance le processus et positionne sa fenetre
/// pour qu'elle s'integre visuellement dans notre UI (sans SetParent qui cause des crashes).
/// Source Lime3DS analysee : github.com/Lime3DS/Lime3DS (GPL 2.0+)
/// </summary>
public sealed class Lime3DSHost : IDisposable
{
    private Process? _process;
    private IntPtr _limeHwnd;
    private long _originalStyle;
    private long _originalExStyle;
    private bool _positioned;
    private readonly string _installPath;
    private readonly string _configPath;
    private readonly string _userPath;

    public event Action? ProcessExited;
    public event Action<IntPtr>? WindowReady;

    public bool IsRunning => _process is { HasExited: false };
    public IntPtr EmulatorWindow => _limeHwnd;
    public bool IsPositioned => _positioned;

    public Lime3DSHost(string installPath)
    {
        _installPath = installPath;
        
        // Lime3DS stocke sa config dans %APPDATA%/Lime3DS ou dans le dossier portable
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lime3DS");
        var portablePath = Path.Combine(installPath, "user");
        
        // Si le dossier portable existe, l'utiliser (mode portable)
        if (Directory.Exists(portablePath))
        {
            _configPath = portablePath;
            _userPath = portablePath;
        }
        else
        {
            _configPath = appData;
            _userPath = appData;
        }
    }

    public string InstallPath => _installPath;
    public string ConfigPath => _configPath;
    public string ExecutablePath => FindLimeExe();

    /// <summary>Configure Lime3DS pour un lancement optimal : plein ecran, sans UI, layout grand ecran.</summary>
    public async Task ConfigureAsync()
    {
        try
        {
            Directory.CreateDirectory(_configPath);
            
            var configFilePath = Path.Combine(_configPath, "qt-config.ini");
            
            // Creer un qt-config.ini pre-configure
            var config = GenerateQtConfig();
            await File.WriteAllTextAsync(configFilePath, config);
            
            Debug.WriteLine($"[Lime3DS] Configuration ecrite dans: {configFilePath}");
            
            // Creer les dossiers necessaires
            Directory.CreateDirectory(Path.Combine(_userPath, "sdmc", "Nintendo 3DS"));
            Directory.CreateDirectory(Path.Combine(_userPath, "nand", "data"));
            Directory.CreateDirectory(Path.Combine(_userPath, "sysdata"));
            Directory.CreateDirectory(Path.Combine(_userPath, "shaders"));
            Directory.CreateDirectory(Path.Combine(_userPath, "textures"));
            Directory.CreateDirectory(Path.Combine(_userPath, "load", "textures"));
            Directory.CreateDirectory(Path.Combine(_userPath, "cheats"));
            Directory.CreateDirectory(Path.Combine(_userPath, "states"));
            Directory.CreateDirectory(Path.Combine(_userPath, "log"));
            
            Debug.WriteLine($"[Lime3DS] Dossiers utilisateur crees dans: {_userPath}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Lime3DS] Erreur configuration: {ex.Message}");
        }
    }

    /// <summary>
    /// Lance Lime3DS avec le jeu specifie.
    /// </summary>
    public async Task<bool> LaunchAsync(string romPath)
    {
        if (_process is { HasExited: false }) return false;

        var exePath = FindLimeExe();
        if (string.IsNullOrEmpty(exePath)) return false;

        // Construire les arguments CLI
        var sb = new StringBuilder();
        sb.Append($"-f -g \"{romPath}\""); // -f = fullscreen, -g = game

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = sb.ToString(),
            WorkingDirectory = _installPath,
            UseShellExecute = false,
            CreateNoWindow = false,
        };

        try
        {
            _process = Process.Start(psi);
            if (_process == null) return false;

            // Attendre que la fenetre Lime3DS apparaisse
            _limeHwnd = await WaitForMainWindowAsync(30_000);
            if (_limeHwnd == IntPtr.Zero)
            {
                Debug.WriteLine("[Lime3DS] MainWindow not found within timeout");
                return false;
            }

            Debug.WriteLine($"[Lime3DS] Found Lime3DS window: 0x{_limeHwnd:X}");

            // Attendre que Lime3DS finisse son initialisation
            await Task.Delay(2000);

            WindowReady?.Invoke(_limeHwnd);

            // Surveiller la fin du processus
            _process.EnableRaisingEvents = true;
            _process.Exited += (_, _) =>
            {
                _positioned = false;
                _limeHwnd = IntPtr.Zero;
                ProcessExited?.Invoke();
            };

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Lime3DS] Launch error: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Positionne la fenetre Lime3DS pour qu'elle s'integre visuellement dans notre UI.
    /// Utilise SetWindowPos au lieu de SetParent pour eviter les crashes OpenGL.
    /// </summary>
    public bool PositionOver(IntPtr hostHwnd, int width, int height)
    {
        if (_limeHwnd == IntPtr.Zero || hostHwnd == IntPtr.Zero)
        {
            Debug.WriteLine($"[Lime3DS] PositionOver failed: limeHwnd={_limeHwnd:X}, hostHwnd={hostHwnd:X}");
            return false;
        }

        try
        {
            // Verifier que la fenetre existe toujours
            if (!Win32.IsWindow(_limeHwnd))
            {
                Debug.WriteLine($"[Lime3DS] Lime3DS window no longer exists");
                return false;
            }

            // Sauvegarder les styles originaux
            _originalStyle = Win32.GetWindowLong(_limeHwnd, Win32.GWL_STYLE);
            _originalExStyle = Win32.GetWindowLong(_limeHwnd, Win32.GWL_EXSTYLE);

            Debug.WriteLine($"[Lime3DS] Original style: 0x{_originalStyle:X}");

            // Retirer les bordures
            var style = _originalStyle;
            style &= ~(Win32.WS_CAPTION | Win32.WS_THICKFRAME | Win32.WS_MINIMIZEBOX | Win32.WS_MAXIMIZEBOX | Win32.WS_SYSMENU);
            style |= Win32.WS_VISIBLE;
            Win32.SetWindowLong(_limeHwnd, Win32.GWL_STYLE, style);

            // Ex style: pas de tool window
            var exStyle = _originalExStyle;
            exStyle &= ~(Win32.WS_EX_APPWINDOW | Win32.WS_EX_WINDOWEDGE);
            Win32.SetWindowLong(_limeHwnd, Win32.GWL_EXSTYLE, exStyle);

            // Appliquer les changements
            Win32.SetWindowPos(_limeHwnd, IntPtr.Zero, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED);

            // Obtenir la position de la fenetre hote
            var hostRect = new RECT();
            Win32.GetWindowRect(hostHwnd, ref hostRect);

            // Positionner Lime3DS exactement sur la fenetre hote
            Win32.SetWindowPos(_limeHwnd, new IntPtr(0), // HWND_TOP
                hostRect.Left, hostRect.Top,
                width, height,
                Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED);

            // Mettre Lime3DS au premier plan
            Win32.ShowWindow(_limeHwnd, Win32.SW_SHOW);
            Win32.SetForegroundWindow(_limeHwnd);
            Win32.SetFocus(_limeHwnd);

            _positioned = true;
            Debug.WriteLine($"[Lime3DS] Positioned at ({hostRect.Left},{hostRect.Top}) size {width}x{height}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Lime3DS] Position error: {ex.Message}");
            return false;
        }
    }

    /// <summary>Met a jour la position de Lime3DS si la fenetre hote bouge.</summary>
    public void UpdatePosition(IntPtr hostHwnd, int width, int height)
    {
        if (_limeHwnd == IntPtr.Zero || !_positioned) return;

        var hostRect = new RECT();
        Win32.GetWindowRect(hostHwnd, ref hostRect);

        Win32.SetWindowPos(_limeHwnd, IntPtr.Zero,
            hostRect.Left, hostRect.Top,
            width, height,
            Win32.SWP_NOZORDER);
    }

    /// <summary>Restore le style original de la fenetre Lime3DS.</summary>
    public void Restore()
    {
        if (_limeHwnd != IntPtr.Zero && _positioned)
        {
            try
            {
                Win32.SetWindowLong(_limeHwnd, Win32.GWL_STYLE, _originalStyle);
                Win32.SetWindowLong(_limeHwnd, Win32.GWL_EXSTYLE, _originalExStyle);
                Win32.SetWindowPos(_limeHwnd, IntPtr.Zero, 0, 0, 0, 0,
                    Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED);
            }
            catch { }
            _positioned = false;
        }
    }

    /// <summary>Termine le processus Lime3DS.</summary>
    public void Stop()
    {
        try
        {
            if (_process is { HasExited: false })
            {
                Restore();
                _process.CloseMainWindow();
                if (!_process.WaitForExit(5000))
                    _process.Kill();
            }
        }
        catch { }
        _process?.Dispose();
        _process = null;
        _limeHwnd = IntPtr.Zero;
        _positioned = false;
    }

    public void Dispose()
    {
        Stop();
    }

    // ── Helpers ──

    private string FindLimeExe()
    {
        // Chercher lime.exe ou lime3ds.exe
        var direct = Path.Combine(_installPath, "lime.exe");
        if (File.Exists(direct)) return direct;
        
        direct = Path.Combine(_installPath, "lime3ds.exe");
        if (File.Exists(direct)) return direct;

        var found = Directory.GetFiles(_installPath, "lime*.exe", SearchOption.AllDirectories).FirstOrDefault();
        return found ?? "";
    }

    private async Task<IntPtr> WaitForMainWindowAsync(int timeoutMs)
    {
        if (_process == null) return IntPtr.Zero;

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            try
            {
                _process.Refresh();
                if (_process.HasExited) break;
                if (_process.MainWindowHandle != IntPtr.Zero)
                    return _process.MainWindowHandle;
            }
            catch { break; }

            await Task.Delay(300);
        }

        try
        {
            _process?.Refresh();
            return _process?.MainWindowHandle ?? IntPtr.Zero;
        }
        catch { return IntPtr.Zero; }
    }

    /// <summary>Genere le contenu de qt-config.ini pour un lancement plein ecran sans UI.</summary>
    private string GenerateQtConfig()
    {
        // Configuration optimisee pour integration :
        // - Plein ecran au lancement
        // - Pas de barre de menu
        // - Layout "Large Screen" (ecran principal + petit ecran en PiP)
        // - Pas de confirmation de sortie
        // - Resolution interne augmentee pour meilleur rendu
        
        return @"[UI]
pathFirstStart=
singleWindowMode=true
confirmClose=false
pauseWhenInactive=false
hideInactiveMouse=true
theme=default
language=en

[Geometry]
fullscreen=true
maximized=false
geometry=@ByteArray()
state=@ByteArray()
renderwindow_geometry=@ByteArray()

[Layout]
layout_option=2
swap_screen=false
upright_screen=false
custom_layout=false
custom_top_left=0
custom_top_top=0
custom_top_right=400
custom_top_bottom=240
custom_bottom_left=40
custom_bottom_top=240
custom_bottom_right=360
custom_bottom_bottom=480
custom_second_layer_opacity=100
factor_3d=0
filter_mode=true
render_3d=0
mono_render_option=0
large_screen_proportion=@Variant(\0\0\0\x87@\x80\0\0)

[Renderer]
graphics_api=1
physical_device=0
spirv_shader_gen=true
async_shader_compilation=true
async_presentation=true
use_disk_shader_cache=true
use_vsync_new=true
resolution_factor=3
frame_limit=100
bg_red=0
bg_green=0
bg_blue=0

[Audio]
audio_emulation=0
enable_audio_stretching=true
volume=1.0
output_type=0
output_device=
input_type=0
input_device=

[Controls]
profile=0

[System]
region=-1
init_clock=0
init_time=946681277
init_time_offset=0
plugin_loader=false
loader_bar=false
is_new_3ds=true
lle_modules=

[Core]
cpu_clock_percentage=100
use_cpu_jit=true

[Debugging]
record_frame_times=false
use_gdbstub=false
gdbstub_port=4000
renderer_debug=false
log_filter=*:Info

[WebService]
enable_telemetry=false
web_api_url=https://api.citra-emu.org
username=
token=

[Miscellaneous]
log_filter=*:Info
enable_discord_presence=false
screenshot_resolution_factor=0

[Utility]
custom_textures=false
async_custom_loading=true
preload_textures=false
dump_textures=false
";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>Win32 API.</summary>
    private static class Win32
    {
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const long WS_CAPTION = 0x00C00000L;
        public const long WS_THICKFRAME = 0x00040000L;
        public const long WS_MINIMIZEBOX = 0x00020000L;
        public const long WS_MAXIMIZEBOX = 0x00010000L;
        public const long WS_SYSMENU = 0x00080000L;
        public const long WS_VISIBLE = 0x10000000L;

        public const long WS_EX_APPWINDOW = 0x00040000L;
        public const long WS_EX_WINDOWEDGE = 0x00000100L;

        public const int SW_SHOW = 5;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_FRAMECHANGED = 0x0020;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern long GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowLongPtr")]
        public static extern long SetWindowLongPtr64(IntPtr hWnd, int nIndex, long dwNewLong);

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowLong")]
        public static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        public static long SetWindowLong(IntPtr hWnd, int nIndex, long value)
        {
            if (IntPtr.Size == 8) return SetWindowLongPtr64(hWnd, nIndex, value);
            else return SetWindowLong32(hWnd, nIndex, (int)value);
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, ref RECT lpRect);
    }
}
