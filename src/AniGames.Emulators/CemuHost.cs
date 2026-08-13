using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AniGames.Emulators;

/// <summary>
/// Heberge CEMU dans notre app : lance le processus et positionne sa fenetre
/// pour qu'elle s'integre visuellement dans notre UI (sans SetParent qui cause des crashes).
/// Source CEMU analysee : github.com/cemu-project/cemu (MPL 2.0)
/// </summary>
public sealed class CemuHost : IDisposable
{
    private Process? _process;
    private IntPtr _cemuHwnd;
    private long _originalStyle;
    private long _originalExStyle;
    private bool _positioned;
    private readonly string _cemuDir;

    public event Action? ProcessExited;
    public event Action<IntPtr>? WindowReady;

    public bool IsRunning => _process is { HasExited: false };
    public IntPtr EmulatorWindow => _cemuHwnd;
    public bool IsPositioned => _positioned;

    public CemuHost(string cemuInstallDir)
    {
        _cemuDir = cemuInstallDir;
    }

    /// <summary>
    /// Lance CEMU avec le jeu specifie.
    /// </summary>
    public async Task<bool> LaunchAsync(string romPath, CemuConfigService? config = null, bool startFullscreen = false)
    {
        if (_process is { HasExited: false }) return false;

        var exePath = FindCemuExe();
        if (string.IsNullOrEmpty(exePath)) return false;

        // Forcer OpenGL pour une meilleure compatibilite
        if (config != null)
        {
            Debug.WriteLine($"[CemuHost] Forcing OpenGL (was: {config.GraphicApiLabel})");
            config.GraphicApi = 0; // 0 = OpenGL
            config.Save();
        }

        // Construire les arguments CLI
        var sb = new StringBuilder();
        sb.Append($"-g \"{romPath}\"");

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = sb.ToString(),
            WorkingDirectory = _cemuDir,
            UseShellExecute = false,
            CreateNoWindow = false,
        };

        try
        {
            _process = Process.Start(psi);
            if (_process == null) return false;

            // Attendre que la fenetre CEMU apparaisse
            _cemuHwnd = await WaitForMainWindowAsync(30_000);
            if (_cemuHwnd == IntPtr.Zero)
            {
                Debug.WriteLine("[CemuHost] MainWindow not found within timeout");
                return false;
            }

            Debug.WriteLine($"[CemuHost] Found CEMU window: 0x{_cemuHwnd:X}");

            // Attendre que CEMU finisse son initialisation
            await Task.Delay(2000);

            WindowReady?.Invoke(_cemuHwnd);

            // Surveiller la fin du processus
            _process.EnableRaisingEvents = true;
            _process.Exited += (_, _) =>
            {
                _positioned = false;
                _cemuHwnd = IntPtr.Zero;
                ProcessExited?.Invoke();
            };

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CemuHost] Launch error: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Positionne la fenetre CEMU pour qu'elle s'integre visuellement dans notre UI.
    /// Utilise SetWindowPos au lieu de SetParent pour eviter les crashes Vulkan/OpenGL.
    /// </summary>
    public bool PositionOver(IntPtr hostHwnd, int width, int height)
    {
        if (_cemuHwnd == IntPtr.Zero || hostHwnd == IntPtr.Zero)
        {
            Debug.WriteLine($"[CemuHost] PositionOver failed: cemuHwnd={_cemuHwnd:X}, hostHwnd={hostHwnd:X}");
            return false;
        }

        try
        {
            // Verifier que la fenetre existe toujours
            if (!Win32.IsWindow(_cemuHwnd))
            {
                Debug.WriteLine($"[CemuHost] CEMU window no longer exists");
                return false;
            }

            // Sauvegarder les styles originaux
            _originalStyle = Win32.GetWindowLong(_cemuHwnd, Win32.GWL_STYLE);
            _originalExStyle = Win32.GetWindowLong(_cemuHwnd, Win32.GWL_EXSTYLE);

            Debug.WriteLine($"[CemuHost] Original style: 0x{_originalStyle:X}");

            // Retirer les bordures
            var style = _originalStyle;
            style &= ~(Win32.WS_CAPTION | Win32.WS_THICKFRAME | Win32.WS_MINIMIZEBOX | Win32.WS_MAXIMIZEBOX | Win32.WS_SYSMENU);
            style |= Win32.WS_VISIBLE;
            Win32.SetWindowLong(_cemuHwnd, Win32.GWL_STYLE, style);

            // Ex style: pas de tool window
            var exStyle = _originalExStyle;
            exStyle &= ~(Win32.WS_EX_APPWINDOW | Win32.WS_EX_WINDOWEDGE);
            Win32.SetWindowLong(_cemuHwnd, Win32.GWL_EXSTYLE, exStyle);

            // Appliquer les changements
            Win32.SetWindowPos(_cemuHwnd, IntPtr.Zero, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED);

            // Obtenir la position de la fenetre hote
            var hostRect = new RECT();
            Win32.GetWindowRect(hostHwnd, ref hostRect);

            // Positionner CEMU exactement sur la fenetre hote
            Win32.SetWindowPos(_cemuHwnd, new IntPtr(0), // HWND_TOP
                hostRect.Left, hostRect.Top,
                width, height,
                Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED);

            // Mettre CEMU au premier plan
            Win32.ShowWindow(_cemuHwnd, Win32.SW_SHOW);
            Win32.SetForegroundWindow(_cemuHwnd);
            Win32.SetFocus(_cemuHwnd);

            _positioned = true;
            Debug.WriteLine($"[CemuHost] Positioned CEMU at ({hostRect.Left},{hostRect.Top}) size {width}x{height}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CemuHost] Position error: {ex.Message}");
            return false;
        }
    }

    /// <summary>Met a jour la position de CEMU si la fenetre hote bouge.</summary>
    public void UpdatePosition(IntPtr hostHwnd, int width, int height)
    {
        if (_cemuHwnd == IntPtr.Zero || !_positioned) return;

        var hostRect = new RECT();
        Win32.GetWindowRect(hostHwnd, ref hostRect);

        Win32.SetWindowPos(_cemuHwnd, IntPtr.Zero,
            hostRect.Left, hostRect.Top,
            width, height,
            Win32.SWP_NOZORDER);
    }

    /// <summary>Restore le style original de la fenetre CEMU.</summary>
    public void Restore()
    {
        if (_cemuHwnd != IntPtr.Zero && _positioned)
        {
            try
            {
                Win32.SetWindowLong(_cemuHwnd, Win32.GWL_STYLE, _originalStyle);
                Win32.SetWindowLong(_cemuHwnd, Win32.GWL_EXSTYLE, _originalExStyle);
                Win32.SetWindowPos(_cemuHwnd, IntPtr.Zero, 0, 0, 0, 0,
                    Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED);
            }
            catch { }
            _positioned = false;
        }
    }

    /// <summary>Termine le processus CEMU.</summary>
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
        _cemuHwnd = IntPtr.Zero;
        _positioned = false;
    }

    public void Dispose()
    {
        Stop();
    }

    // ── Helpers ──

    private string FindCemuExe()
    {
        var direct = Path.Combine(_cemuDir, "Cemu.exe");
        if (File.Exists(direct)) return direct;

        var found = Directory.GetFiles(_cemuDir, "Cemu.exe", SearchOption.AllDirectories).FirstOrDefault();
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
