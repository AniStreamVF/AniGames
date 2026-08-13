using System;
using System.Runtime.InteropServices;
using System.Threading;
using Ryujinx.Audio;
using Ryujinx.Audio.Backends.Common;
using Ryujinx.Audio.Common;
using Ryujinx.Audio.Integration;
using Ryujinx.Memory;
using static Ryujinx.Audio.Integration.IHardwareDeviceDriver;

namespace AniGames.Emulators.Ryujinx;

/// <summary>
/// Driver audio qui n'emet aucun son : il capture le flot PCM16 de la console
/// dans un buffer circulaire, consomme par AniGames (ReadAudioSamples).
/// Miroir du DummyHardwareDeviceDriver de Ryujinx + capture.
/// </summary>
public sealed class EmbeddedAudioDriver : IHardwareDeviceDriver
{
    private readonly ManualResetEvent _updateRequiredEvent;
    private readonly ManualResetEvent _pauseEvent;
    private readonly DynamicRingBuffer _pcm16Buffer = new(64 * 1024);

    private volatile uint _sampleRate = 48000;
    private volatile uint _channelCount = 2;

    public static bool IsSupported => true;

    public float Volume { get; set; } = 1.0f;

    public uint SampleRate => _sampleRate;
    public uint ChannelCount => _channelCount;

    public int AvailableSamplesBytes => _pcm16Buffer.Length;

    public EmbeddedAudioDriver()
    {
        _updateRequiredEvent = new ManualResetEvent(false);
        _pauseEvent = new ManualResetEvent(true);
    }

    public IHardwareDeviceSession OpenDeviceSession(Direction direction, IVirtualMemoryManager memoryManager, SampleFormat sampleFormat, uint sampleRate, uint channelCount)
    {
        if (sampleRate == 0)
        {
            sampleRate = Constants.TargetSampleRate;
        }

        if (channelCount == 0)
        {
            channelCount = 2;
        }

        _sampleRate = sampleRate;
        _channelCount = channelCount;

        if (direction == Direction.Output)
        {
            return new EmbeddedAudioSessionOutput(this, memoryManager, sampleFormat, sampleRate, channelCount);
        }

        return new EmbeddedAudioSessionInput(this, memoryManager);
    }

    public ManualResetEvent GetUpdateRequiredEvent()
    {
        return _updateRequiredEvent;
    }

    public ManualResetEvent GetPauseEvent()
    {
        return _pauseEvent;
    }

    public bool SupportsDirection(Direction direction)
    {
        return direction == Direction.Output;
    }

    public bool SupportsSampleRate(uint sampleRate)
    {
        return true;
    }

    public bool SupportsSampleFormat(SampleFormat sampleFormat)
    {
        return true;
    }

    public bool SupportsChannelCount(uint channelCount)
    {
        return channelCount is 1 or 2 or 6;
    }

    /// <summary>
    /// Lit jusqu'à <paramref name="maxBytes"/> octets de PCM16 (interleaved,
    /// little endian) depuis le flot capte. Retourne le nombre d'octets lus.
    /// </summary>
    public int ReadSamples(byte[] dest, int offset, int maxBytes)
    {
        return _pcm16Buffer.Read(dest, offset, maxBytes);
    }

    internal void PushPcm(byte[] data)
    {
        _pcm16Buffer.Write(data, 0, data.Length);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        _pauseEvent.Dispose();
    }
}

/// <summary>
/// Session de sortie qui convertit les echantillons guest en PCM16
/// interleaved et les pousse dans le buffer du driver.
/// </summary>
internal sealed class EmbeddedAudioSessionOutput : HardwareDeviceSessionOutputBase
{
    private readonly EmbeddedAudioDriver _driver;
    private float _volume;
    private long _playedSampleCount;

    public EmbeddedAudioSessionOutput(EmbeddedAudioDriver driver, IVirtualMemoryManager memoryManager, SampleFormat requestedSampleFormat, uint requestedSampleRate, uint requestedChannelCount)
        : base(memoryManager, requestedSampleFormat, requestedSampleRate, requestedChannelCount)
    {
        _driver = driver;
        _volume = 1.0f;
    }

    public override void QueueBuffer(AudioBuffer buffer)
    {
        if (buffer.Data is { Length: > 0 } data)
        {
            _driver.PushPcm(ToPcm16(data));
            Interlocked.Add(ref _playedSampleCount, (long)GetSampleCount(buffer));
        }

        _driver.GetUpdateRequiredEvent().Set();
    }

    private byte[] ToPcm16(byte[] data)
    {
        if (RequestedSampleFormat == SampleFormat.PcmInt16)
        {
            return data;
        }

        if (RequestedSampleFormat == SampleFormat.PcmFloat && (data.Length & 3) == 0)
        {
            int sampleCount = data.Length / 4;
            var output = new byte[sampleCount * 2];

            ReadOnlySpan<float> floats = MemoryMarshal.Cast<byte, float>(data);

            for (int i = 0; i < sampleCount; i++)
            {
                float sample = Math.Clamp(floats[i], -1.0f, 1.0f);
                short pcm = (short)(sample * short.MaxValue);
                output[i * 2] = (byte)(pcm & 0xFF);
                output[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
            }

            return output;
        }

        return Array.Empty<byte>();
    }

    public override void UnregisterBuffer(AudioBuffer buffer)
    {
    }

    public override bool WasBufferFullyConsumed(AudioBuffer buffer)
    {
        return true;
    }

    public override void SetVolume(float volume)
    {
        _volume = volume;
    }

    public override float GetVolume()
    {
        return _volume;
    }

    public override ulong GetPlayedSampleCount()
    {
        return (ulong)Interlocked.Read(ref _playedSampleCount);
    }

    public override void Start()
    {
    }

    public override void Stop()
    {
    }

    public override void PrepareToClose()
    {
    }

    public override void Dispose()
    {
    }
}

/// <summary>
/// Session d'entree (micro) sans operation - aucun appareil n'est branche.
/// </summary>
internal sealed class EmbeddedAudioSessionInput : IHardwareDeviceSession
{
    private readonly EmbeddedAudioDriver _driver;
    private readonly IVirtualMemoryManager _memoryManager;

    public EmbeddedAudioSessionInput(EmbeddedAudioDriver driver, IVirtualMemoryManager memoryManager)
    {
        _driver = driver;
        _memoryManager = memoryManager;
    }

    public bool RegisterBuffer(AudioBuffer buffer)
    {
        return false;
    }

    public void UnregisterBuffer(AudioBuffer buffer)
    {
    }

    public void QueueBuffer(AudioBuffer buffer)
    {
    }

    public bool WasBufferFullyConsumed(AudioBuffer buffer)
    {
        return true;
    }

    public void SetVolume(float volume)
    {
    }

    public float GetVolume()
    {
        return 0.0f;
    }

    public ulong GetPlayedSampleCount()
    {
        return 0;
    }

    public void Start()
    {
    }

    public void Stop()
    {
    }

    public void PrepareToClose()
    {
    }

    public void Dispose()
    {
    }
}