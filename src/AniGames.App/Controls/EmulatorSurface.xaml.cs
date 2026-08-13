using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using AniGames.Emulators;

namespace AniGames.App.Controls;

/// <summary>
/// Surface de rendu pour BizHawk. Recoit les frames ARGB du core
/// et les affiche via un WriteableBitmap. Gere aussi l'input clavier.
/// </summary>
public partial class EmulatorSurface : UserControl
{
    private BizHawkHost? _host;
    private WriteableBitmap? _bitmap;
    private bool _isAttached;

    // Mapping clavier → boutons du core
    private static readonly Dictionary<Key, string> DefaultKeyMap = new()
    {
        // NES/SNES standard
        { Key.Z, "B" },        // B (ou A selon core)
        { Key.X, "A" },        // A (ou B selon core)
        { Key.A, "Y" },
        { Key.S, "X" },
        { Key.Up, "P1 Up" },
        { Key.Down, "P1 Down" },
        { Key.Left, "P1 Left" },
        { Key.Right, "P1 Right" },
        { Key.Enter, "Start" },
        { Key.RightShift, "Select" },
        { Key.Q, "L" },
        { Key.W, "R" },
    };

    public EmulatorSurface()
    {
        InitializeComponent();
        Focusable = true;
        Loaded += (_, _) => Focus();
    }

    /// <summary>Attache le host BizHawk et commence le rendu.</summary>
    public void Attach(BizHawkHost host)
    {
        if (_isAttached) Detach();

        _host = host;
        _host.FrameReady += OnFrameReady;
        _host.EmulationStopped += OnEmulationStopped;
        _isAttached = true;

        // Initialiser le bitmap si on a les dimensions
        if (host.VideoWidth > 0 && host.VideoHeight > 0)
        {
            InitBitmap(host.VideoWidth, host.VideoHeight);
        }
    }

    /// <summary>Detache le host.</summary>
    public void Detach()
    {
        if (!_isAttached) return;
        if (_host != null)
        {
            _host.FrameReady -= OnFrameReady;
            _host.EmulationStopped -= OnEmulationStopped;
        }
        _host = null;
        _isAttached = false;
    }

    private void OnFrameReady()
    {
        if (_host == null) return;

        var frame = _host.GetLatestFrame();
        if (frame == null) return;

        var (buffer, width, height) = frame.Value;

        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                // Creer ou redimensionner le bitmap si necessaire
                if (_bitmap == null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
                {
                    InitBitmap(width, height);
                }

                if (_bitmap == null) return;

                // Copier les pixels ARGB dans le WriteableBitmap
                _bitmap.Lock();
                try
                {
                    var backBuffer = _bitmap.BackBuffer;
                    var size = width * height * 4; // 4 bytes per pixel (BGRA)
                    
                    // Convertir ARGB → BGRA (BizHawk donne ARGB, WPF attend BGRA)
                    unsafe
                    {
                        var src = buffer;
                        var dst = (byte*)backBuffer;
                        
                        for (int i = 0; i < buffer.Length; i++)
                        {
                            var pixel = src[i];
                            // ARGB → BGRA
                            dst[i * 4 + 0] = (byte)(pixel);       // B
                            dst[i * 4 + 1] = (byte)(pixel >> 8);   // G
                            dst[i * 4 + 2] = (byte)(pixel >> 16);  // R
                            dst[i * 4 + 3] = (byte)(pixel >> 24);  // A
                        }
                    }

                    _bitmap.AddDirtyRect(new System.Windows.Int32Rect(0, 0, width, height));
                }
                finally
                {
                    _bitmap.Unlock();
                }

                FrameImage.Source = _bitmap;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[EmulatorSurface] Render error: {ex.Message}");
            }
        });
    }

    private void InitBitmap(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        _bitmap = new WriteableBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null);
        FrameImage.Source = _bitmap;
    }

    private void OnEmulationStopped()
    {
        Dispatcher.BeginInvoke(() =>
        {
            FrameImage.Source = null;
            _bitmap = null;
        });
    }

    // ── Input clavier ──

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (_host == null) return;

        if (DefaultKeyMap.TryGetValue(e.Key, out var buttonName))
        {
            _host.SetButton(buttonName, true);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        if (_host == null) return;

        if (DefaultKeyMap.TryGetValue(e.Key, out var buttonName))
        {
            _host.SetButton(buttonName, false);
            e.Handled = true;
        }
    }
}
