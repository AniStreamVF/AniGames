using System;
using System.Collections.Generic;
using System.Numerics;
using Ryujinx.Common.Configuration.Hid;
using Ryujinx.Common.Configuration.Hid.Controller;
using Ryujinx.Input;
using StickInputId = Ryujinx.Input.StickInputId;
using ConfigStickInputId = Ryujinx.Common.Configuration.Hid.Controller.StickInputId;

namespace AniGames.Emulators.Ryujinx;

/// <summary>
/// Manette virtuelle pilotee par l'application (connectee directement au
/// service Hid de la console, comme un vrai pad SDL2 le serait).
/// </summary>
public sealed class VirtualGamepad : IGamepad
{
    private readonly VirtualGamepadDriver _driver;
    private readonly int _index;

    private readonly bool[] _buttons = new bool[(int)GamepadButtonInputId.Count];
    private readonly float[] _sticks = new float[(int)StickInputId.Count * 2];

    private readonly Dictionary<GamepadButtonInputId, GamepadButtonInputId> _buttonsUserMapping = new();
    private readonly ConfigStickInputId[] _stickUserMapping = new ConfigStickInputId[2];

    private float _triggerThreshold = 0.5f;

    public string Id => VirtualGamepadDriver.GetPadId(_index);
    public string Name => $"Virtual Gamepad {_index + 1}";
    public bool IsConnected => true;
    public GamepadFeaturesFlag Features => GamepadFeaturesFlag.None;

    internal VirtualGamepad(VirtualGamepadDriver driver, int index)
    {
        _driver = driver;
        _index = index;
    }

    public event Action? RumbleRequestedLocal;

    public void SetButton(GamepadButtonInputId button, bool pressed)
    {
        if (button >= 0 && (int)button < _buttons.Length)
        {
            _buttons[(int)button] = pressed;
        }
    }

    public void SetStick(StickInputId stick, float x, float y)
    {
        int stickIndex = (int)StickInputIdToConfig(stick);
        _sticks[stickIndex * 2] = Math.Clamp(x, -1.0f, 1.0f);
        _sticks[stickIndex * 2 + 1] = Math.Clamp(y, -1.0f, 1.0f);
    }

    public bool IsPressed(GamepadButtonInputId inputId)
    {
        return (int)inputId >= 0 && (int)inputId < _buttons.Length && _buttons[(int)inputId];
    }

    public (float, float) GetStick(StickInputId inputId)
    {
        int stickIndex = (int)StickInputIdToConfig(inputId);
        return (_sticks[stickIndex * 2], _sticks[stickIndex * 2 + 1]);
    }

    public Vector3 GetMotionData(MotionInputId inputId)
    {
        return Vector3.Zero;
    }

    public void SetTriggerThreshold(float triggerThreshold)
    {
        _triggerThreshold = triggerThreshold;
    }

    public void SetConfiguration(InputConfig configuration)
    {
        if (configuration is not StandardControllerInputConfig config)
        {
            return;
        }

        lock (_buttonsUserMapping)
        {
            _buttonsUserMapping.Clear();

            _stickUserMapping[(int)StickInputId.Left] = config.LeftJoyconStick.Joystick;
            _stickUserMapping[(int)StickInputId.Right] = config.RightJoyconStick.Joystick;

            AddMapping(GamepadButtonInputId.LeftStick, config.LeftJoyconStick.StickButton);
            AddMapping(GamepadButtonInputId.DpadUp, config.LeftJoycon.DpadUp);
            AddMapping(GamepadButtonInputId.DpadDown, config.LeftJoycon.DpadDown);
            AddMapping(GamepadButtonInputId.DpadLeft, config.LeftJoycon.DpadLeft);
            AddMapping(GamepadButtonInputId.DpadRight, config.LeftJoycon.DpadRight);
            AddMapping(GamepadButtonInputId.Minus, config.LeftJoycon.ButtonMinus);
            AddMapping(GamepadButtonInputId.LeftShoulder, config.LeftJoycon.ButtonL);
            AddMapping(GamepadButtonInputId.LeftTrigger, config.LeftJoycon.ButtonZl);
            AddMapping(GamepadButtonInputId.SingleRightTrigger0, config.LeftJoycon.ButtonSr);
            AddMapping(GamepadButtonInputId.SingleLeftTrigger0, config.LeftJoycon.ButtonSl);

            AddMapping(GamepadButtonInputId.RightStick, config.RightJoyconStick.StickButton);
            AddMapping(GamepadButtonInputId.A, config.RightJoycon.ButtonA);
            AddMapping(GamepadButtonInputId.B, config.RightJoycon.ButtonB);
            AddMapping(GamepadButtonInputId.X, config.RightJoycon.ButtonX);
            AddMapping(GamepadButtonInputId.Y, config.RightJoycon.ButtonY);
            AddMapping(GamepadButtonInputId.Plus, config.RightJoycon.ButtonPlus);
            AddMapping(GamepadButtonInputId.RightShoulder, config.RightJoycon.ButtonR);
            AddMapping(GamepadButtonInputId.RightTrigger, config.RightJoycon.ButtonZr);
            AddMapping(GamepadButtonInputId.SingleRightTrigger1, config.RightJoycon.ButtonSr);
            AddMapping(GamepadButtonInputId.SingleLeftTrigger1, config.RightJoycon.ButtonSl);

            SetTriggerThreshold(config.TriggerThreshold);
        }
    }

    private void AddMapping(GamepadButtonInputId from, GamepadInputId to)
    {
        _buttonsUserMapping[from] = (GamepadButtonInputId)(int)to;
    }

    public GamepadStateSnapshot GetStateSnapshot()
    {
        return IGamepad.GetStateSnapshot(this);
    }

    public GamepadStateSnapshot GetMappedStateSnapshot()
    {
        GamepadStateSnapshot rawState = GetStateSnapshot();
        GamepadStateSnapshot result = default;

        lock (_buttonsUserMapping)
        {
            if (_buttonsUserMapping.Count == 0)
            {
                return rawState;
            }

            foreach (var entry in _buttonsUserMapping)
            {
                if (entry.Key == GamepadButtonInputId.Unbound || entry.Value == GamepadButtonInputId.Unbound)
                {
                    continue;
                }

                // Do not touch state of button already pressed
                if (!result.IsPressed(entry.Value))
                {
                    result.SetPressed(entry.Value, rawState.IsPressed(entry.Key));
                }
            }

            (float leftStickX, float leftStickY) = rawState.GetStick(ToBaseStick(_stickUserMapping[(int)StickInputId.Left]));
            (float rightStickX, float rightStickY) = rawState.GetStick(ToBaseStick(_stickUserMapping[(int)StickInputId.Right]));

            result.SetStick(StickInputId.Left, leftStickX, leftStickY);
            result.SetStick(StickInputId.Right, rightStickX, rightStickY);
        }

        return result;
    }

    private static StickInputId ToBaseStick(ConfigStickInputId id)
    {
        return id switch
        {
            ConfigStickInputId.Left => StickInputId.Left,
            _ => StickInputId.Right,
        };
    }

    private static ConfigStickInputId StickInputIdToConfig(StickInputId id)
    {
        return id switch
        {
            StickInputId.Left => ConfigStickInputId.Left,
            _ => ConfigStickInputId.Right,
        };
    }

    public void Rumble(float lowFrequency, float highFrequency, uint durationMs)
    {
        _driver.RaiseRumble(_index, lowFrequency, highFrequency, durationMs);
    }

    public void Dispose()
    {
    }
}

/// <summary>
/// Driver qui presente les manettes virtuelles programmables de l'application
/// comme des pads SDL2 standards vis-a-vis du coeur Ryujinx.
/// </summary>
public sealed class VirtualGamepadDriver : IGamepadDriver
{
    private const string PadIdPrefix = "virtual-gamepad-";

    private readonly VirtualGamepad[] _pads;

    public string DriverName => "AniGames";

    public ReadOnlySpan<string> GamepadsIds
    {
        get
        {
            var ids = new string[_pads.Length];
            for (int i = 0; i < _pads.Length; i++)
            {
                ids[i] = GetPadId(i);
            }

            return ids;
        }
    }

    public event Action<string>? OnGamepadConnected;
    public event Action<string>? OnGamepadDisconnected;

    public VirtualGamepadDriver()
    {
        _pads = new VirtualGamepad[RyujinxHost.MaxPads];
        for (int i = 0; i < _pads.Length; i++)
        {
            _pads[i] = new VirtualGamepad(this, i);
        }
    }

    public VirtualGamepad? GetPad(int playerIndex)
    {
        return playerIndex >= 0 && playerIndex < _pads.Length ? _pads[playerIndex] : null;
    }

    public IGamepad? GetGamepad(string id)
    {
        for (int i = 0; i < _pads.Length; i++)
        {
            if (_pads[i].Id == id)
            {
                return _pads[i];
            }
        }

        return null;
    }

    internal void RaiseRumble(int index, float low, float high, uint durationMs)
    {
        RumbleRequested?.Invoke(index, low, high, durationMs);
    }

    public event Action<int, float, float, uint>? RumbleRequested;

    public static string GetPadId(int index)
    {
        return PadIdPrefix + index;
    }

    public void Dispose()
    {
        OnGamepadConnected = null;
        OnGamepadDisconnected = null;
    }
}