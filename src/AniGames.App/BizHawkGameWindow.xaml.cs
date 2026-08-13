using System.Windows;
using System.Windows.Input;
using AniGames.Emulators;

namespace AniGames.App;

/// <summary>
/// Fenetre plein ecran qui lance un jeu BizHawk (NES, SNES, GB, GBA, N64, etc.)
/// Le jeu tourne DANS notre app - pas de fenetre separee, pas de processus externe.
/// Comme une vraie console : tu lances, tu joues, tu fermes.
/// </summary>
public partial class BizHawkGameWindow : Window
{
    private BizHawkHost? _host;

    public BizHawkGameWindow()
    {
        InitializeComponent();

        // Escape pour quitter (comme Home sur Switch)
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                StopAndClose();
            }
        };
    }

    /// <summary>Lance le jeu BizHawk et l'integre dans cette fenetre.</summary>
    public async Task LaunchAsync(BizHawkHost host, string romPath, string? systemId = null)
    {
        _host = host;

        LoadingSub.Text = "Chargement du core...";

        // Charger la ROM dans BizHawk (sur thread pool car peut etre long)
        var loaded = await Task.Run(() => host.LoadRom(romPath, systemId));

        if (!loaded)
        {
            LoadingTitle.Text = "Erreur";
            LoadingSub.Text = "Impossible de charger ce jeu.\nFormat non supporte ou ROM corrompue.";
            LoadingBar.Visibility = Visibility.Collapsed;
            return;
        }

        LoadingSub.Text = $"Core: {host.SystemId} - Demarrage...";

        // Attacher la surface de rendu AVANT de demarrer l'emulation
        EmulatorView.Attach(host);

        // Attendre un peu pour que le bitmap soit initialise
        await Task.Delay(200);

        // Demarrer la boucle d'emulation
        LoadingSub.Text = "C'est parti !";
        host.StartEmulation();

        // Cacher le loading
        await Task.Delay(500);
        LoadingOverlay.Visibility = Visibility.Collapsed;

        // Quand BizHawk arrete l'emulation, fermer cette fenetre
        host.EmulationStopped += () =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsLoaded) Close();
            });
        };

        // Garder le focus sur la surface pour l'input
        EmulatorView.Focus();
    }

    /// <summary>Arrete l'emulation et ferme la fenetre.</summary>
    public void StopAndClose()
    {
        _host?.StopEmulation();
        EmulatorView.Detach();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _host?.StopEmulation();
        EmulatorView.Detach();
        _host?.Dispose();
        base.OnClosed(e);
    }
}
