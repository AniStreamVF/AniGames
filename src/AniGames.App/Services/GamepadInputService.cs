using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AniGames.App.Services;

/// <summary>
/// Entrées de jeu réelles : manette XInput (connexion, boutons, batterie,
/// vibration via xinput1_4.dll) + repli clavier (flèches / Entrée / Échap).
/// </summary>
public sealed class GamepadInputService
{
    public event Action? OnUp;
    public event Action? OnDown;
    public event Action? OnLeft;
    public event Action? OnRight;
    public event Action? OnActivate;
    public event Action? OnBack;
    public event Action? OnQuick;
    public event Action? OnOverlay;
    public event Action? OnHomeHold;  // Home button held > 500ms
    public event Action? OnX;         // Bouton X (triangle/action secondaire)
    public event Action? OnY;         // Bouton Y (action tertiaire)
    public event Action? OnLeftBumper;   // LB
    public event Action? OnRightBumper;  // RB
    public event Action<int>? OnAdjust;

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

    private const int StickThreshold = 20000; // ~60 % de course (max 32767)

    private readonly DispatcherTimer _poll;
    private readonly Dictionary<string, DateTime> _pressedAt = new();
    private readonly Dictionary<string, DateTime> _lastFired = new();
    private bool _xinputUsable = true;
    private bool _connected;

    public GamepadInputService()
    {
        _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _poll.Tick += (s, e) => PollGamepad();
        _poll.Start();
    }

    /// <summary>Vrai si au moins une manette XInput est réellement branchée.</summary>
    public bool IsGamepadConnected
    {
        get
        {
            if (!_xinputUsable) return false;
            try
            {
                for (uint i = 0; i < 4; i++)
                {
                    if (XInputGetState(i, out _) == 0)
                        return true;
                }
            }
            catch (DllNotFoundException) { _xinputUsable = false; }
            catch (EntryPointNotFoundException) { _xinputUsable = false; }
            return false;
        }
    }

    /// <summary>
    /// Niveau de batterie réel de la première manette connectée (0-100).
    /// Une manette filaire (sans batterie) rapporte 100.
    /// </summary>
    public int GamepadBatteryPercent()
    {
        if (!_xinputUsable) return 0;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out _) != 0) continue;
                if (XInputGetBatteryInformation(i, 0, out var info) != 0) return 100;
                // BatteryType 1 = filaire : pas de batterie à mesurer.
                if (info.BatteryType == 1) return 100;
                return info.BatteryLevel switch
                {
                    0 => 5,    // Empty
                    1 => 25,   // Low
                    2 => 60,   // Medium
                    3 => 100,  // Full
                    _ => 100,
                };
            }
        }
        catch (DllNotFoundException) { _xinputUsable = false; }
        catch (EntryPointNotFoundException) { _xinputUsable = false; }
        return 0;
    }

    public bool InvertSticks { get; set; }

    /// <summary>Fait réellement vibrer la première manette connectée. False si aucune.</summary>
    public bool TryVibrate(int durationMs = 280)
    {
        if (!_xinputUsable) return false;
        if (!AppServices.Ui.VibrationEnabled) return false;

        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out _) != 0) continue;

                var strength = (ushort)(ushort.MaxValue * Math.Clamp(AppServices.Ui.VibrationIntensity, 0, 100) / 100.0);
                var vib = new XINPUT_VIBRATION { wLeftMotorSpeed = strength, wRightMotorSpeed = strength };
                XInputSetState(i, ref vib);

                var index = i;
                Task.Run(async () =>
                {
                    await Task.Delay(Math.Max(50, durationMs));
                    var stop = new XINPUT_VIBRATION();
                    try { XInputSetState(index, ref stop); } catch { }
                });
                return true;
            }
        }
        catch (DllNotFoundException) { _xinputUsable = false; }
        catch (EntryPointNotFoundException) { _xinputUsable = false; }
        return false;
    }

    /// <summary>Attach keyboard event handler to a window.</summary>
    public void AttachWindow(Window window)
    {
        window.PreviewKeyDown += (s, e) => HandleKey(e);
    }

    // ------------------------------------------------------------------
    //  Manette XInput
    // ------------------------------------------------------------------

    private void PollGamepad()
    {
        if (!_xinputUsable) return;

        XINPUT_STATE state = default;
        bool found = false;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out state) == 0)
                {
                    found = true;
                    break;
                }
            }
        }
        catch (DllNotFoundException) { _xinputUsable = false; return; }
        catch (EntryPointNotFoundException) { _xinputUsable = false; return; }

        if (!found)
        {
            if (_connected)
            {
                _pressedAt.Clear();
                _lastFired.Clear();
            }
            _connected = false;
            return;
        }
        _connected = true;

        var buttons = state.Gamepad.wButtons;

        // Stick gauche converti en directions (seuil anti-drift).
        bool stickUp = state.Gamepad.sThumbLY > StickThreshold;
        bool stickDown = state.Gamepad.sThumbLY < -StickThreshold;
        bool stickLeft = state.Gamepad.sThumbLX < -StickThreshold;
        bool stickRight = state.Gamepad.sThumbLX > StickThreshold;

        bool up = (buttons & BtnDPadUp) != 0 || stickUp;
        bool down = (buttons & BtnDPadDown) != 0 || stickDown;
        bool left = (buttons & BtnDPadLeft) != 0 || stickLeft;
        bool right = (buttons & BtnDPadRight) != 0 || stickRight;

        if (InvertSticks)
        {
            (up, down) = (down, up);
            (left, right) = (right, left);
        }

        // Directions : répétition quand on maintient (navigation dans les grilles).
        FireWithRepeat("up", up, OnUp, repeat: true);
        FireWithRepeat("down", down, OnDown, repeat: true);
        FireWithRepeat("left", left, OnLeft, repeat: true);
        FireWithRepeat("right", right, OnRight, repeat: true);

        // Boutons : front montant uniquement.
        FireWithRepeat("a", (buttons & BtnA) != 0, OnActivate, repeat: false);
        FireWithRepeat("b", (buttons & BtnB) != 0, OnBack, repeat: false);
        FireWithRepeat("back", (buttons & BtnBack) != 0, OnQuick, repeat: false);
        FireWithRepeat("x", (buttons & BtnX) != 0, OnX, repeat: false);
        FireWithRepeat("y", (buttons & BtnY) != 0, OnY, repeat: false);

        // Touches d'épaule : OnLeftBumper/OnRightBumper = front montant (onglets),
        // OnAdjust = répétition pour les sliders.
        if ((buttons & BtnLeftShoulder) != 0)
        {
            FireWithRepeat("lb_edge", (buttons & BtnLeftShoulder) != 0, OnLeftBumper, repeat: false);
            FireWithRepeat("lb", (buttons & BtnLeftShoulder) != 0, () => OnAdjust?.Invoke(-1), repeat: true);
        }
        else
        {
            _pressedAt.Remove("lb");
            _lastFired.Remove("lb");
            _pressedAt.Remove("lb_edge");
            _lastFired.Remove("lb_edge");
        }

        if ((buttons & BtnRightShoulder) != 0)
        {
            FireWithRepeat("rb_edge", (buttons & BtnRightShoulder) != 0, OnRightBumper, repeat: false);
            FireWithRepeat("rb", (buttons & BtnRightShoulder) != 0, () => OnAdjust?.Invoke(+1), repeat: true);
        }
        else
        {
            _pressedAt.Remove("rb");
            _lastFired.Remove("rb");
            _pressedAt.Remove("rb_edge");
            _lastFired.Remove("rb_edge");
        }
        
        // Start/Home : press court = overlay, maintien long = side panel
        bool startPressed = (buttons & BtnStart) != 0;
        FireHomeButton(startPressed);
    }

    /// <summary>Déclenche l'action sur pression, avec auto-répétition optionnelle au maintien.</summary>
    private void FireWithRepeat(string key, bool pressed, Action? action, bool repeat)
    {
        if (!pressed)
        {
            _pressedAt.Remove(key);
            _lastFired.Remove(key);
            return;
        }

        var now = DateTime.UtcNow;
        if (!_pressedAt.TryGetValue(key, out var since))
        {
            _pressedAt[key] = now;
            _lastFired[key] = now;
            action?.Invoke();
            return;
        }

        if (repeat
            && now - since > TimeSpan.FromMilliseconds(400)
            && now - _lastFired[key] > TimeSpan.FromMilliseconds(110))
        {
            _lastFired[key] = now;
            action?.Invoke();
        }
    }

    /// <summary>Home button: press court = overlay (OnOverlay), maintien > 500ms = side panel (OnHomeHold).</summary>
    private DateTime? _homePressedAt;
    private bool _homeFiredHold;

    private void FireHomeButton(bool pressed)
    {
        if (!pressed)
        {
            // Relâchement : si pas encore déclenché le hold, c'est un press court → overlay
            if (_homePressedAt != null && !_homeFiredHold)
            {
                OnOverlay?.Invoke();
            }
            _homePressedAt = null;
            _homeFiredHold = false;
            return;
        }

        var now = DateTime.UtcNow;
        if (_homePressedAt == null)
        {
            _homePressedAt = now;
            _homeFiredHold = false;
            return;
        }

        // Maintien > 500ms → side panel
        if (!_homeFiredHold && now - _homePressedAt.Value > TimeSpan.FromMilliseconds(500))
        {
            _homeFiredHold = true;
            OnHomeHold?.Invoke();
        }
    }

    // ------------------------------------------------------------------
    //  Clavier (repli)
    // ------------------------------------------------------------------

    private void HandleKey(KeyEventArgs e)
    {
        bool up = e.Key == Key.Up, down = e.Key == Key.Down;
        bool left = e.Key == Key.Left, right = e.Key == Key.Right;

        if (InvertSticks && (up || down || left || right))
        {
            (up, down) = (down, up);
            (left, right) = (right, left);
        }

        if (up) { OnUp?.Invoke(); e.Handled = true; }
        else if (down) { OnDown?.Invoke(); e.Handled = true; }
        else if (left) { OnLeft?.Invoke(); e.Handled = true; }
        else if (right) { OnRight?.Invoke(); e.Handled = true; }
        else if (e.Key is Key.Enter or Key.Space) { OnActivate?.Invoke(); e.Handled = true; }
        else if (e.Key is Key.Back or Key.Escape)
        {
            if (e.OriginalSource is TextBox or PasswordBox)
                return;

            var parent = e.OriginalSource as DependencyObject;
            while (parent != null)
            {
                if (parent is TextBox or PasswordBox)
                    return;
                parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
            }

            OnBack?.Invoke();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------
    //  Interop XInput
    // ------------------------------------------------------------------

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

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_VIBRATION
    {
        public ushort wLeftMotorSpeed;
        public ushort wRightMotorSpeed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_BATTERY_INFORMATION
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint dwUserIndex, out XINPUT_STATE pState);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint dwUserIndex, ref XINPUT_VIBRATION pVibration);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XINPUT_BATTERY_INFORMATION pBatteryInformation);
}
