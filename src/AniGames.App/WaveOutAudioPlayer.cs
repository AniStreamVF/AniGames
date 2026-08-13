using System;
using System.Runtime.InteropServices;
using System.Threading;
using AniGames.Emulators.Ryujinx;
using AniGames.App.Services;

namespace AniGames.App;

/// <summary>
/// Joue le flot PCM16 du host Ryujinx via waveOut (winmm). Un thread
/// d'arrière-plan vide la file du host dans des blocs pré-alloués ;
/// chaque bloc est réutilisé dès que Windows a fini de le jouer.
/// </summary>
public sealed class WaveOutAudioPlayer : IDisposable
{
    private const int BlockSamples = 2048;
    private const int BlockCount = 4;

    private RyujinxHost? _host;
    private IntPtr _hWaveOut = IntPtr.Zero;
    private readonly bool[] _busy = new bool[BlockCount];
    private readonly byte[][] _blocks = new byte[BlockCount][];
    private readonly GCHandle[] _blockPins = new GCHandle[BlockCount];
    private readonly WAVEHDR[] _headers = new WAVEHDR[BlockCount];
    private readonly IntPtr[] _headerPtrs = new IntPtr[BlockCount];

    private volatile bool _running;
    private Thread? _thread;

    private const uint WAVE_FORMAT_PCM = 1;
    private const uint CALLBACK_NULL = 0;
    private const uint WAVE_MAPPER = 0xFFFFFFFF;
    private const uint WHDR_DONE = 0x00000001;

    public bool IsActive => _running;

    /// <summary>Ouvre le périphérique waveOut et lance le thread de lecture.</summary>
    public bool Start(RyujinxHost host)
    {
        _host = host;

        uint channels = (uint)Math.Max(2, host.AudioChannelCount);
        uint rate = Math.Max(48000u, host.AudioSampleRate);

        var fmt = new WAVEFORMATEX
        {
            wFormatTag = (ushort)WAVE_FORMAT_PCM,
            nChannels = (ushort)channels,
            nSamplesPerSec = rate,
            wBitsPerSample = 16,
            nBlockAlign = (ushort)(channels * 2),
            cbSize = 0
        };
        fmt.nAvgBytesPerSec = fmt.nSamplesPerSec * fmt.nBlockAlign;

        uint result = WaveOutOpen(out _hWaveOut, WAVE_MAPPER, ref fmt, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
        if (result != 0)
        {
            _hWaveOut = IntPtr.Zero;
            System.Diagnostics.Debug.WriteLine($"[Audio] WaveOutOpen failed: 0x{result:X}");
            return false;
        }

        int blockBytes = BlockSamples * 2 * (int)channels;
        for (int i = 0; i < BlockCount; i++)
        {
            _blocks[i] = new byte[blockBytes];
            _blockPins[i] = GCHandle.Alloc(_blocks[i], GCHandleType.Pinned);
            _headers[i] = new WAVEHDR { lpData = _blockPins[i].AddrOfPinnedObject(), dwLoops = 0 };
            _headerPtrs[i] = Marshal.AllocHGlobal(Marshal.SizeOf<WAVEHDR>());
        }

        _running = true;
        _thread = new Thread(AudioThread)
        {
            Name = "AniGames.AudioOut",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal
        };
        _thread.Start();
        return true;
    }

    private void AudioThread()
    {
        int channels = (int)Math.Max(2u, _host!.AudioChannelCount);

        while (_running)
        {
            bool didWork = false;

            for (int i = 0; i < BlockCount; i++)
            {
                if (_busy[i])
                {
                    // Windows a-t-il fini de jouer ce bloc ? (dwFlags est mis à
                    // jour dans la structure native par winmm.)
                    var native = Marshal.PtrToStructure<WAVEHDR>(_headerPtrs[i]);
                    if ((native.dwFlags & WHDR_DONE) == 0) continue;
                    WaveOutUnprepareHeader(_hWaveOut, _headerPtrs[i], Marshal.SizeOf<WAVEHDR>());
                    _busy[i] = false;
                }

                int read = _host.ReadAudioSamples(_blocks[i], 0, _blocks[i].Length);
                if (read <= 0) continue;

                // Mono demandé : mixer les 2 canaux stéréo.
                if (AppServices.Ui.MonoAudio && channels == 2)
                {
                    for (int s = 0; s < read / 4; s++)
                    {
                        int l = _blocks[i][s * 4] | (_blocks[i][s * 4 + 1] << 8);
                        int r = _blocks[i][s * 4 + 2] | (_blocks[i][s * 4 + 3] << 8);
                        short m = (short)((l + r) / 2);
                        _blocks[i][s * 4] = (byte)(m & 0xFF);
                        _blocks[i][s * 4 + 1] = (byte)((m >> 8) & 0xFF);
                        _blocks[i][s * 4 + 2] = _blocks[i][s * 4];
                        _blocks[i][s * 4 + 3] = _blocks[i][s * 4 + 1];
                    }
                }

                _headers[i].dwBufferLength = (uint)read;
                _headers[i].dwFlags = 0;
                Marshal.StructureToPtr(_headers[i], _headerPtrs[i], false);

                if (WaveOutPrepareHeader(_hWaveOut, _headerPtrs[i], Marshal.SizeOf<WAVEHDR>()) != 0) continue;
                if (WaveOutWrite(_hWaveOut, _headerPtrs[i], Marshal.SizeOf<WAVEHDR>()) != 0)
                {
                    WaveOutUnprepareHeader(_hWaveOut, _headerPtrs[i], Marshal.SizeOf<WAVEHDR>());
                    continue;
                }

                _busy[i] = true;
                didWork = true;
            }

            if (!didWork) Thread.Sleep(2);
        }
    }

    public void Stop()
    {
        _running = false;
        var t = _thread;
        _thread = null;
        t?.Join(500);

        if (_hWaveOut != IntPtr.Zero)
        {
            WaveOutReset(_hWaveOut);
            for (int i = 0; i < BlockCount; i++)
            {
                if (_busy[i]) WaveOutUnprepareHeader(_hWaveOut, _headerPtrs[i], Marshal.SizeOf<WAVEHDR>());
                _busy[i] = false;
            }
            WaveOutClose(_hWaveOut);
            _hWaveOut = IntPtr.Zero;
        }

        for (int i = 0; i < BlockCount; i++)
        {
            if (_blockPins[i].IsAllocated) _blockPins[i].Free();
            if (_headerPtrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(_headerPtrs[i]);
        }
    }

    public void Dispose() => Stop();

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint WaveOutOpen(out IntPtr hwo, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern uint WaveOutClose(IntPtr hwo);

    [DllImport("winmm.dll")]
    private static extern uint WaveOutPrepareHeader(IntPtr hwo, IntPtr pwh, int cbwh);

    [DllImport("winmm.dll")]
    private static extern uint WaveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, int cbwh);

    [DllImport("winmm.dll")]
    private static extern uint WaveOutWrite(IntPtr hwo, IntPtr pwh, int cbwh);

    [DllImport("winmm.dll")]
    private static extern uint WaveOutReset(IntPtr hwo);
}