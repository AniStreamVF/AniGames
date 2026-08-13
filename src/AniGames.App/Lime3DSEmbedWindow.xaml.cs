using System.Windows;
using System.Windows.Interop;
using AniGames.Emulators;

namespace AniGames.App;

/// <summary>
/// Fenetre qui integre visuellement Lime3DS pour les jeux 3DS.
/// Au lieu d'embedding Win32 (qui crash avec OpenGL),
/// on positionne Lime3DS exactement sur notre fenetre.
/// </summary>
public partial class Lime3DSEmbedWindow : Window
{
    private Lime3DSHost? _limeHost;
    private IntPtr _ourHwnd;

    public Lime3DSEmbedWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        LocationChanged += (_, _) => UpdateLimePosition();
        SizeChanged += (_, _) => UpdateLimePosition();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Obtenir le HWND de notre fenetre
        var helper = new WindowInteropHelper(this);
        _ourHwnd = helper.EnsureHandle();
    }

    private void UpdateLimePosition()
    {
        if (_limeHost != null && _ourHwnd != IntPtr.Zero)
        {
            var width = (int)ActualWidth;
            var height = (int)ActualHeight;
            _limeHost.UpdatePosition(_ourHwnd, width, height);
        }
    }

    /// <summary>Lance Lime3DS et le positionne sur notre fenetre.</summary>
    public async Task LaunchAndEmbedAsync(Lime3DSHost host, string romPath)
    {
        _limeHost = host;

        // Configurer Lime3DS avant le lancement
        LoadingSub.Text = "Configuration de l'emulateur...";
        await host.ConfigureAsync();

        // Lancer Lime3DS
        LoadingSub.Text = "Demarrage du jeu 3DS...";
        var launched = await host.LaunchAsync(romPath);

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

        // Positionner Lime3DS sur notre fenetre
        LoadingSub.Text = "Integration...";
        var width = (int)ActualWidth;
        var height = (int)ActualHeight;
        host.PositionOver(_ourHwnd, width, height);

        // Cacher le loading
        await Task.Delay(500);
        LoadingOverlay.Visibility = Visibility.Collapsed;

        // Quand Lime3DS se ferme, fermer cette fenetre
        host.ProcessExited += () =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsLoaded) Close();
            });
        };
    }

    /// <summary>Arrete Lime3DS et ferme la fenetre.</summary>
    public void StopAndClose()
    {
        _limeHost?.Restore();
        _limeHost?.Stop();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _limeHost?.Restore();
        base.OnClosed(e);
    }
}
