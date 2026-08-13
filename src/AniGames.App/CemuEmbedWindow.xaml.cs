using System.Windows;
using System.Windows.Interop;
using AniGames.Emulators;

namespace AniGames.App;

/// <summary>
/// Fenetre qui integre visuellement CEMU pour les jeux Wii U.
/// Au lieu d'embedding Win32 (qui crash avec Vulkan/OpenGL),
/// on positionne CEMU exactement sur notre fenetre.
/// </summary>
public partial class CemuEmbedWindow : Window
{
    private CemuHost? _cemuHost;
    private IntPtr _ourHwnd;

    public CemuEmbedWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        LocationChanged += (_, _) => UpdateCemuPosition();
        SizeChanged += (_, _) => UpdateCemuPosition();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Obtenir le HWND de notre fenetre
        var helper = new WindowInteropHelper(this);
        _ourHwnd = helper.EnsureHandle();
    }

    private void UpdateCemuPosition()
    {
        if (_cemuHost != null && _ourHwnd != IntPtr.Zero)
        {
            var width = (int)ActualWidth;
            var height = (int)ActualHeight;
            _cemuHost.UpdatePosition(_ourHwnd, width, height);
        }
    }

    /// <summary>Lance CEMU et le positionne sur notre fenetre.</summary>
    public async Task LaunchAndEmbedAsync(CemuHost host, string romPath, CemuConfigService? config)
    {
        _cemuHost = host;

        // Lancer CEMU
        LoadingSub.Text = "Demarrage du jeu...";
        var launched = await host.LaunchAsync(romPath, config);

        if (!launched)
        {
            LoadingTitle.Text = "Erreur";
            LoadingSub.Text = "Impossible de demarrer le jeu.";
            LoadingBar.Visibility = Visibility.Collapsed;
            await Task.Delay(2000);
            Close();
            return;
        }

        // Attendre que notre HWND soit pret
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);

        // Positionner CEMU sur notre fenetre
        LoadingSub.Text = "Integration...";
        var width = (int)ActualWidth;
        var height = (int)ActualHeight;
        host.PositionOver(_ourHwnd, width, height);

        // Cacher le loading
        await Task.Delay(500);
        LoadingOverlay.Visibility = Visibility.Collapsed;

        // Quand CEMU se ferme, fermer cette fenetre
        host.ProcessExited += () =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsLoaded) Close();
            });
        };
    }

    /// <summary>Arrete CEMU et ferme la fenetre.</summary>
    public void StopAndClose()
    {
        _cemuHost?.Restore();
        _cemuHost?.Stop();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _cemuHost?.Restore();
        base.OnClosed(e);
    }
}
