using System.Runtime.InteropServices;

namespace AniGames.App.Services;

/// <summary>
/// Volume maître réel du système via Core Audio (IAudioEndpointVolume) —
/// le véritable endpoint de sortie Windows. Repli sur waveOut si indisponible.
/// </summary>
public static class AudioVolume
{
    /// <summary>Règle le volume maître Windows (0.0 → 1.0).</summary>
    public static void SetSystemVolume(double fraction)
    {
        var level = (float)Math.Clamp(fraction, 0.0, 1.0);
        try
        {
            var endpoint = GetEndpointVolume();
            if (endpoint != null)
            {
                try
                {
                    endpoint.SetMasterVolumeLevelScalar(level, Guid.Empty);
                    return;
                }
                finally
                {
                    Marshal.ReleaseComObject(endpoint);
                }
            }
        }
        catch
        {
            // Core Audio indisponible : on tente le repli waveOut.
        }

        try
        {
            uint v = (uint)(Math.Clamp(fraction, 0.0, 1.0) * 0xFFFF);
            waveOutSetVolume(IntPtr.Zero, v | (v << 16));
        }
        catch
        {
            // Aucun périphérique de sortie : ignoré.
        }
    }

    /// <summary>Volume maître actuel (0.0 → 1.0, -1 si indisponible).</summary>
    public static double GetSystemVolume()
    {
        try
        {
            var endpoint = GetEndpointVolume();
            if (endpoint != null)
            {
                try
                {
                    endpoint.GetMasterVolumeLevelScalar(out var level);
                    return Math.Clamp(level, 0f, 1f);
                }
                finally
                {
                    Marshal.ReleaseComObject(endpoint);
                }
            }
        }
        catch
        {
            // Repli waveOut ci-dessous.
        }

        try
        {
            waveOutGetVolume(IntPtr.Zero, out uint v);
            return (v & 0xFFFF) / (double)0xFFFF;
        }
        catch
        {
            return -1;
        }
    }

    private static IAudioEndpointVolume? GetEndpointVolume()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        try
        {
            // eRender = 0, eMultimedia = 1
            enumerator.GetDefaultAudioEndpoint(0, 1, out var device);
            if (device == null) return null;
            try
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                device.Activate(ref iid, 1, IntPtr.Zero, out var activated);
                return (IAudioEndpointVolume)activated;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutSetVolume(IntPtr hwo, uint dwVolume);

    [DllImport("winmm.dll")]
    private static extern int waveOutGetVolume(IntPtr hwo, out uint dwVolume);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId(out IntPtr id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint channelCount);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, Guid eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, Guid eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid eventContext);
        [PreserveSig] int GetMute(out bool mute);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
        [PreserveSig] int VolumeStepUp(Guid eventContext);
        [PreserveSig] int VolumeStepDown(Guid eventContext);
        [PreserveSig] int QueryHardwareSupport(out uint hardwareSupportMask);
        [PreserveSig] int GetVolumeRange(out float minDb, out float maxDb, out float incrementDb);
    }
}
