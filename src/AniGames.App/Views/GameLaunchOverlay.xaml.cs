using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AniGames.Core.Models;
using AniGames.App.Services;

namespace AniGames.App.Views;

public partial class GameLaunchOverlay : UserControl
{
    private DispatcherTimer? _progressTimer;
    private int _currentProgress = 0;

    public event Action? OnLoadingComplete;

    public GameLaunchOverlay()
    {
        InitializeComponent();
    }

    public void SetGame(Game game)
    {
        GameTitle.Text = game.Title;
        GamePlatform.Text = PlatformCatalog.GetDisplayName(game.Platform).ToUpper();
        
        _currentProgress = 0;
        ProgressBar.Width = 0;
        ProgressText.Text = "";

        // Utiliser ArtworkService.GetCover qui gère maintenant les URLs HTTP/HTTPS et fichiers locaux
        string? coverSource = null;

        if (!string.IsNullOrEmpty(game.CoverUrl) && !game.CoverUrl.Contains("placeholder.com"))
            coverSource = game.CoverUrl;
        else if (!string.IsNullOrEmpty(game.BackgroundUrl) && !game.BackgroundUrl.Contains("placeholder.com"))
            coverSource = game.BackgroundUrl;

        if (!string.IsNullOrEmpty(coverSource))
        {
            try
            {
                var coverImage = ArtworkService.GetCover(coverSource, game.Title);
                CoverImage.Source = coverImage;
                BackgroundImage.Source = coverImage;
            }
            catch
            {
                CoverImage.Source = ArtworkService.GetCover(game.CoverColor, game.Title);
                BackgroundImage.Source = null;
            }
        }
        else
        {
            CoverImage.Source = ArtworkService.GetCover(game.CoverColor, game.Title);
            BackgroundImage.Source = null;
        }

        StartProgressAnimation();
    }

    private void StartProgressAnimation()
    {
        // Arrêter un éventuel timer précédent (double appel à SetGame).
        _progressTimer?.Stop();
        _progressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };

        _progressTimer.Tick += (s, e) =>
        {
            var nav = AppServices.Navigation;

            // Échec du lancement : on s'arrête là, la fermeture est gérée par la navigation.
            if (nav.LaunchState == LaunchPhase.Failed || nav.LaunchState == LaunchPhase.None)
            {
                _progressTimer?.Stop();
                return;
            }

            // Progression réaliste : jusqu'à 90% pendant le démarrage, 100%
            // uniquement quand le processus émulateur a réellement démarré.
            if (nav.LaunchState == LaunchPhase.Ready)
                _currentProgress = 100;
            else if (_currentProgress < 90)
                _currentProgress += 2;

            var percent = Math.Min(_currentProgress, 100);
            var trackWidth = (ActualWidth > 240 ? ActualWidth : SystemParameters.PrimaryScreenWidth) - 240;
            ProgressBar.Width = trackWidth * percent / 100.0;
            ProgressText.Text = percent >= 100 ? "" : $"{percent}";

            if (percent >= 100)
            {
                _progressTimer?.Stop();
                OnLoadingComplete?.Invoke();
            }
        };

        _progressTimer.Start();
    }

    public void Stop()
    {
        _progressTimer?.Stop();
    }
}
