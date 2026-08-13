using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AniGames.App.Services;

namespace AniGames.App;

/// <summary>
/// Fenêtre plein écran d'AniGames qui affiche le jeu Nintendo Switch
/// (moteur Ryujinx headless en processus enfant, fenêtre SDL épinglée par
/// reparenting). Aucune fenêtre externe, aucun popup : le jeu est visible
/// uniquement dans cette fenêtre.
/// </summary>
public partial class SwitchGameWindow : Window
{
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;

    private Process? _proc;
    private SwitchEmbedHost? _embedHost;
    private IntPtr _childHwnd;
    private bool _userClosing;
    private bool _gameActive;

    private readonly DispatcherTimer _padPoll;
    private readonly HashSet<uint> _heldKeys = new();

    public SwitchGameWindow()
    {
        InitializeComponent();
        PreviewKeyDown += OnKeyDown;
        PreviewKeyUp += OnKeyUp;

        _padPoll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _padPoll.Tick += (_, _) => PollGamepad();

        if (Environment.GetEnvironmentVariable("ANIGAMES_DEBUG_GRID") == "1")
        {
            BuildDebugGrid();
            DebugGrid.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// Remplit la grille graduée X:0-100 / Y:0-100 superposée à l'écran
    /// (diagnostic visuel : le joueur lit les coordonnées du rectangle du jeu).
    /// </summary>
    private void BuildDebugGrid()
    {
        var canvas = DebugGridCanvas;
        var bright = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 255, 255, 255));
        var dim = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(120, 255, 255, 255));

        for (int v = 0; v <= 100; v += 10)
        {
            bool major = v is 0 or 100;

            var vline = new System.Windows.Shapes.Rectangle
            {
                Width = major ? 0.5 : 0.3,
                Height = 100,
                Fill = major ? bright : dim,
            };
            Canvas.SetLeft(vline, v);
            Canvas.SetTop(vline, 0);
            canvas.Children.Add(vline);

            var hline = new System.Windows.Shapes.Rectangle
            {
                Width = 100,
                Height = major ? 0.5 : 0.3,
                Fill = major ? bright : dim,
            };
            Canvas.SetLeft(hline, 0);
            Canvas.SetTop(hline, v);
            canvas.Children.Add(hline);

            var lblX = new System.Windows.Controls.TextBlock
            {
                Text = $"X{v}",
                Foreground = bright,
                FontSize = 2.6,
                FontWeight = FontWeights.Bold,
            };
            Canvas.SetLeft(lblX, v - 8);
            Canvas.SetTop(lblX, 3);
            canvas.Children.Add(lblX);

            var lblY = new System.Windows.Controls.TextBlock
            {
                Text = $"Y{v}",
                Foreground = bright,
                FontSize = 2.6,
                FontWeight = FontWeights.Bold,
            };
            Canvas.SetLeft(lblY, 3);
            Canvas.SetTop(lblY, v - 2);
            canvas.Children.Add(lblY);
        }
    }

    /// <summary>
    /// Lance le moteur Switch en processus enfant, attend sa fenêtre cachée
    /// puis l'épingle dans cette fenêtre. Retourne false en cas d'échec.
    /// </summary>
    public async Task<bool> LaunchAsync(string romPath)
    {
        try
        {
            var launcher = Path.Combine(AppContext.BaseDirectory, "AniGames.SwitchLauncher.exe");
            if (!File.Exists(launcher))
            {
                LoadingTitle.Text = "Moteur Switch introuvable";
                LoadingSub.Text = "Republier l'application pour restaurer le moteur.";
                LoadingBar.Visibility = Visibility.Collapsed;
                return false;
            }

            var dataRoot = Path.Combine(AppServices.Ui.StorageRoot, "Saves", "Ryujinx");

            var psi = new ProcessStartInfo
            {
                FileName = launcher,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                Arguments = string.Format("--root-data-dir \"{0}\" --enable-keyboard \"{1}\"", dataRoot, romPath),
            };
            psi.Environment["ANIGAMES_EMBED"] = "1";
            psi.Environment["ANIGAMES_EMBED_WIDTH"] = ((int)Math.Max(1, ActualWidth)).ToString();
            psi.Environment["ANIGAMES_EMBED_HEIGHT"] = ((int)Math.Max(1, ActualHeight)).ToString();

            _proc = Process.Start(psi);
            if (_proc == null)
            {
                LoadingTitle.Text = "Impossible de lancer le moteur";
                LoadingBar.Visibility = Visibility.Collapsed;
                return false;
            }

            _proc.EnableRaisingEvents = true;
            _proc.OutputDataReceived += OnOutputLine;
            _proc.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    Debug.WriteLine($"[SwitchEngine] {e.Data}");
            };
            _proc.Exited += (_, _) => OnEngineExited();
            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();

            // Attend la fenêtre cachée du moteur (elle est créée au tout début
            // du boot, avant même l'écran titre du jeu).
            LoadingSub.Text = "Démarrage du moteur...";
            for (int i = 0; i < 360; i++)
            {
                if (_childHwnd != IntPtr.Zero) break;
                if (_proc.HasExited) break;
                await Task.Delay(250);
            }

            if (_childHwnd == IntPtr.Zero || _proc.HasExited)
            {
                LoadingTitle.Text = "Impossible de lancer le jeu";
                LoadingSub.Text = "Le moteur Switch n'a pas pu démarrer.";
                LoadingBar.Visibility = Visibility.Collapsed;
                return false;
            }

            // Épingler la fenêtre du jeu dans la nôtre.
            _embedHost = new SwitchEmbedHost(_childHwnd);
            EmbedSlot.Children.Add(_embedHost);
            _embedHost.Visibility = Visibility.Visible;
            GameSurface.LayoutUpdated += OnGameSurfaceLayoutUpdated;
            await Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateLayout));
            await Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _embedHost.RefreshSize()));

            await Task.Delay(500);
            LoadingOverlay.Visibility = Visibility.Collapsed;

            _gameActive = true;
            _padPoll.Start();
            Focus();
            return true;
        }
        catch (Exception ex)
        {
            LoadingTitle.Text = "Impossible de lancer le jeu";
            LoadingSub.Text = ex.Message;
            LoadingBar.Visibility = Visibility.Collapsed;
            return false;
        }
    }

    /// <summary>Ferme proprement le jeu (WM_CLOSE puis Kill) et la fenêtre.</summary>
    public void StopAndClose()
    {
        if (_userClosing) return;
        _userClosing = true;
        _gameActive = false;

        try
        {
            var proc = _proc;
            _proc = null;

            if (proc != null && !proc.HasExited)
            {
                // Ordre de fermeture propre : SDL reçoit WM_CLOSE -> événement
                // de fermeture -> sauvegardes écrites, processus quitte.
                if (_childHwnd != IntPtr.Zero)
                {
                    SendMessage(_childHwnd, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                    if (!proc.WaitForExit(5000))
                    {
                        proc.Kill(true);
                    }
                }
                else if (!proc.WaitForExit(3000))
                {
                    proc.Kill(true);
                }
                proc.Dispose();
            }
        }
        catch { }
        finally
        {
            Close();
        }
    }

    private void OnEngineExited()
    {
        // Le moteur s'est arrêté tout seul (crash, menu système, etc.).
        Dispatcher.BeginInvoke(() =>
        {
            _gameActive = false;
            if (!_userClosing) Close();
        });
    }

    private void OnGameSurfaceLayoutUpdated(object? sender, EventArgs e)
    {
        // WPF n'arrange pas toujours le HwndHost après réalisation ; on pousse
        // explicitement la taille du jeu à chaque passe de layout.
        _embedHost?.RefreshSize();
    }

    private void OnOutputLine(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Data)) return;
        if (e.Data.StartsWith("ANIGAMES_HWND=0x", StringComparison.OrdinalIgnoreCase))
        {
            string hex = e.Data.Substring("ANIGAMES_HWND=0x".Length);
            IntPtr hwnd = (IntPtr)Convert.ToInt64(hex, 16);
            Interlocked.CompareExchange(ref _childHwnd, hwnd, IntPtr.Zero);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            StopAndClose();
            e.Handled = true;
            return;
        }

        if (_gameActive && _childHwnd != IntPtr.Zero)
        {
            int vk = KeyInterop.VirtualKeyFromKey(e.Key);
            PostKey(vk, false);
            e.Handled = true;
        }
    }

    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (!_gameActive || _childHwnd == IntPtr.Zero) return;
        int vk = KeyInterop.VirtualKeyFromKey(e.Key);
        PostKey(vk, true);
        e.Handled = true;
    }

    private void PostKey(int vk, bool isUp)
    {
        uint scan = (uint)MapVirtualKey((uint)vk, 0);
        uint lParam = 1u | (scan << 16);
        if (IsExtendedKey(vk)) lParam |= 0x01000000;
        if (isUp) lParam |= 0xC0000000;
        PostMessage(_childHwnd, isUp ? WmKeyUp : WmKeyDown, (IntPtr)vk, (IntPtr)lParam);
    }

    private static bool IsExtendedKey(int vk)
    {
        return vk is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 // PgUp..Arrows
            or 0x2D or 0x2E                                        // Insert / Delete
            or 0x5B or 0x5C or 0x5D                                // Win / Apps
            or 0x0D or 0x13;                                       // Numpad Enter / Pause
    }

    // ── Manette XInput -> touches clavier (configuration par défaut du moteur) ──

    private const ushort BtnDPadUp = 0x0001;
    private const ushort BtnDPadDown = 0x0002;
    private const ushort BtnDPadLeft = 0x0004;
    private const ushort BtnDPadRight = 0x0008;
    private const ushort BtnStart = 0x0010;
    private const ushort BtnBack = 0x0020;
    private const ushort BtnLeftShoulder = 0x0100;
    private const ushort BtnRightShoulder = 0x0200;
    private const ushort BtnA = 0x1000;
    private const ushort BtnB = 0x2000;
    private const ushort BtnX = 0x4000;
    private const ushort BtnY = 0x8000;

    private static readonly (ushort Mask, uint Vk)[] PadToKey =
    {
        (BtnDPadUp, 0x26), (BtnDPadDown, 0x28), (BtnDPadLeft, 0x25), (BtnDPadRight, 0x27),
        (BtnA, 0x5A),      // A -> Z
        (BtnB, 0x58),      // B -> X
        (BtnY, 0x43),      // Y -> C
        (BtnX, 0x56),      // X -> V
        (BtnLeftShoulder, 0x45),  // L -> E
        (BtnRightShoulder, 0x55), // R -> U
        (BtnStart, 0xBB),  // Plus -> Oem+
        (BtnBack, 0xBD),   // Minus -> Oem-
    };

    private void PollGamepad()
    {
        if (!_gameActive || _childHwnd == IntPtr.Zero) return;

        XINPUT_STATE state = default;
        bool found = false;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out state) == 0) { found = true; break; }
            }
        }
        catch (DllNotFoundException) { _padPoll.Stop(); return; }
        catch (EntryPointNotFoundException) { _padPoll.Stop(); return; }

        if (!found)
        {
            foreach (var key in _heldKeys.ToArray()) SetPadKey(key, false);
            return;
        }

        var held = new HashSet<uint>();
        var w = state.Gamepad.wButtons;

        // Stick gauche -> WASD, stick droit -> IJKL
        void Stick(uint up, uint down, uint left, uint right, short sx, short sy)
        {
            if (sy < -8000) held.Add(up); else if (sy > 8000) held.Add(down);
            if (sx < -8000) held.Add(left); else if (sx > 8000) held.Add(right);
        }
        Stick(0x57, 0x53, 0x41, 0x44, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);
        Stick(0x49, 0x4B, 0x4A, 0x4C, state.Gamepad.sThumbRX, state.Gamepad.sThumbRY);

        foreach (var (mask, vk) in PadToKey)
        {
            if ((w & mask) != 0) held.Add(vk);
        }

        foreach (var vk in _heldKeys)
        {
            if (!held.Contains(vk)) SetPadKey(vk, false);
        }
        foreach (var vk in held)
        {
            if (!_heldKeys.Contains(vk)) SetPadKey(vk, true);
        }

        _heldKeys.Clear();
        _heldKeys.UnionWith(held);
    }

    private void SetPadKey(uint vk, bool down)
    {
        if (_childHwnd == IntPtr.Zero) return;
        PostKey((int)vk, !down);
    }

    protected override void OnClosed(EventArgs e)
    {
        _gameActive = false;
        _padPoll.Stop();
        _userClosing = true;

        if (_proc != null)
        {
            var proc = _proc;
            _proc = null;
            try
            {
                if (!proc.HasExited) proc.Kill(true);
            }
            catch { }
            try { proc.Dispose(); } catch { }
        }
        base.OnClosed(e);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint dwUserIndex, out XINPUT_STATE pState);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}